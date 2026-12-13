using System.Text;
using System.Xml;

using CheatEngine.Mcp.Core.Files;

namespace CheatEngine.Mcp.Core.Tables;

/// <summary>One page of saved table records. An opaque table has no known total.</summary>
public sealed record CheatTableRecordPage(
	CheatTableFormat Format,
	int? Total,
	IReadOnlyList<CheatTableRecord> Records,
	int? NextOffset);

/// <summary>A saved record with its position and bounded ancestor descriptions.</summary>
public sealed record CheatTableRecord(
	int Index,
	int? ParentIndex,
	int Depth,
	string Description,
	string? VariableType,
	IReadOnlyList<string> AncestorDescriptions);

/// <summary>Reads record metadata from a held table without loading the table into Cheat Engine.</summary>
public static class CheatTableRecordReader
{
	private const int MaximumDescriptionLength = 256;
	private const int MaximumVariableTypeLength = 64;
	private const int MaximumAncestorLength = 128;
	private const int MaximumAncestors = 8;

	/// <summary>Reads a page in saved order, optionally filtered by a literal description substring.</summary>
	public static CheatTableRecordPage Read(HeldFile file, int offset, int limit, string? descriptionContains,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
		cancellationToken.ThrowIfCancellationRequested();

		string? search = string.IsNullOrEmpty(descriptionContains) ? null : descriptionContains;
		List<bool>? matches = search is null ? null : [];
		int total = 0;
		RecordReader matcher = new(search, captureMetadata: false,
			start: (_, _) => matches?.Add(false),
			finish: entry =>
			{
				bool matched = search is null || entry.Matches;
				if (matches is not null)
				{
					matches[entry.Index] = matched;
				}

				if (matched)
				{
					total++;
				}
			});
		CheatTableInspection inspection = CheatTableInspector.Inspect(file, reader =>
		{
			cancellationToken.ThrowIfCancellationRequested();
			matcher.Observe(reader);
		});
		cancellationToken.ThrowIfCancellationRequested();
		if (!inspection.IsInspected)
		{
			return Unavailable(inspection.Format);
		}

		if (offset >= total)
		{
			return new CheatTableRecordPage(inspection.Format, total, [], null);
		}

		int count = Math.Min(limit, total - offset);
		int[] indices = PageIndices(matches, offset, count);
		try
		{
			CheatTableRecord[] records = ReadPage(file.Content, indices, cancellationToken);
			int? nextOffset = offset + count < total ? offset + count : null;
			return new CheatTableRecordPage(inspection.Format, total, records, nextOffset);
		}
		catch (XmlException)
		{
			return Unavailable(CheatTableFormat.Unparseable);
		}
	}

	private static CheatTableRecordPage Unavailable(CheatTableFormat format)
	{
		return new CheatTableRecordPage(format, null, [], null);
	}

	private static int[] PageIndices(List<bool>? matches, int offset, int count)
	{
		if (matches is null)
		{
			return Enumerable.Range(offset, count).ToArray();
		}

		int[] indices = new int[count];
		int skipped = 0;
		int selected = 0;
		for (int index = 0; index < matches.Count && selected < count; index++)
		{
			if (matches[index] && skipped++ >= offset)
			{
				indices[selected++] = index;
			}
		}

		return indices;
	}

	private static CheatTableRecord[] ReadPage(ReadOnlyMemory<byte> bytes, int[] indices, CancellationToken token)
	{
		// An entry can put its description after its children. Retain the selected entries and their nearest
		// ancestors until their fields have been read. The first pass has already checked the complete XML.
		List<PendingRecord> pending = new(indices.Length);
		RecordReader collector = new(search: null, captureMetadata: true,
			start: (entry, ancestors) =>
			{
				if (pending.Count < indices.Length && indices[pending.Count] == entry.Index)
				{
					int count = Math.Min(ancestors.Count, MaximumAncestors);
					Entry[] context = new Entry[count];
					ancestors.CopyTo(ancestors.Count - count, context, 0, count);
					pending.Add(new PendingRecord(entry, context));
				}
			});
		using XmlReader reader = CheatTableInspector.OpenXml(bytes);
		while (reader.Read())
		{
			token.ThrowIfCancellationRequested();
			collector.Observe(reader);
			if (pending.Count == indices.Length && !collector.HasOpenEntries)
			{
				break;
			}
		}

		token.ThrowIfCancellationRequested();
		return pending.Select(static record => record.ToRecord()).ToArray();
	}

	private static string Truncate(ReadOnlySpan<char> text, int limit)
	{
		if (text.Length > limit)
		{
			int length = char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
			text = text[..length];
		}

		return text.ToString();
	}

	private sealed class RecordReader(
		string? search,
		bool captureMetadata,
		Action<Entry, List<Entry>> start,
		Action<Entry>? finish = null)
	{
		private readonly List<Entry> _open = [];
		private bool _rootEntriesSeen;
		private bool _rootEntriesOpen;
		private int _nextIndex;
		private Field _field;
		private string? _firstText;
		private StringBuilder? _text;

		internal bool HasOpenEntries => _open.Count > 0;

		internal void Observe(XmlReader reader)
		{
			Entry? entry = _open.Count == 0 ? null : _open[^1];
			switch (reader.NodeType)
			{
				case XmlNodeType.Element:
					OpenElement(reader, entry);
					break;
				case XmlNodeType.EndElement:
					CloseElement(reader, entry);
					break;
				case XmlNodeType.Text:
				case XmlNodeType.CDATA:
				case XmlNodeType.SignificantWhitespace:
					if (entry is not null && _field is not Field.None && reader.Depth > entry.XmlDepth + 1)
					{
						AddText(reader.Value);
					}

					break;
			}
		}

		private void OpenElement(XmlReader reader, Entry? parent)
		{
			int depth = reader.Depth;
			bool directlyInEntries = parent is null
				? _rootEntriesOpen && depth == 2
				: parent.ChildrenOpen && depth == parent.XmlDepth + 2;
			if (directlyInEntries && reader.Name == "CheatEntry")
			{
				Entry entry = new(_nextIndex++, parent?.Index, _open.Count, depth);
				start(entry, _open);
				if (reader.IsEmptyElement)
				{
					finish?.Invoke(entry);
				}
				else
				{
					_open.Add(entry);
				}

				return;
			}

			if (parent is null)
			{
				if (depth == 1 && !_rootEntriesSeen && reader.Name == "CheatEntries")
				{
					_rootEntriesSeen = true;
					_rootEntriesOpen = !reader.IsEmptyElement;
				}

				return;
			}

			if (depth != parent.XmlDepth + 1)
			{
				return;
			}

			switch (reader.Name)
			{
				case "CheatEntries" when !parent.ChildrenSeen:
					parent.ChildrenSeen = true;
					parent.ChildrenOpen = !reader.IsEmptyElement;
					break;
				case "Description" when (captureMetadata || search is not null) && !parent.HasDescription:
					parent.HasDescription = true;
					StartField(reader, parent, Field.Description);
					break;
				case "VariableType" when captureMetadata && !parent.HasVariableType:
					parent.HasVariableType = true;
					StartField(reader, parent, Field.VariableType);
					break;
			}
		}

		private void CloseElement(XmlReader reader, Entry? entry)
		{
			if (entry is null)
			{
				if (reader.Depth == 1 && reader.Name == "CheatEntries")
				{
					_rootEntriesOpen = false;
				}

				return;
			}

			int depth = reader.Depth;
			if (depth == entry.XmlDepth)
			{
				_open.RemoveAt(_open.Count - 1);
				finish?.Invoke(entry);
			}
			else if (depth == entry.XmlDepth + 1)
			{
				if (_field is not Field.None)
				{
					CompleteField(entry);
				}
				else if (reader.Name == "CheatEntries")
				{
					entry.ChildrenOpen = false;
				}
			}
		}

		private void StartField(XmlReader reader, Entry entry, Field field)
		{
			_field = field;
			if (reader.IsEmptyElement)
			{
				CompleteField(entry);
			}
		}

		private void AddText(string value)
		{
			if (_firstText is null)
			{
				_firstText = value;
				return;
			}

			_text ??= new StringBuilder(_firstText);
			_text.Append(value);
		}

		private void CompleteField(Entry entry)
		{
			string text = _text?.ToString() ?? _firstText ?? string.Empty;
			if (_field is Field.Description)
			{
				ReadOnlySpan<char> description = text.AsSpan();
				if (description.Length >= 2 && description[0] == '"' && description[^1] == '"')
				{
					description = description[1..^1];
				}

				if (search is not null)
				{
					entry.Matches = description.Contains(search.AsSpan(), StringComparison.OrdinalIgnoreCase);
				}

				if (captureMetadata)
				{
					entry.Description = Truncate(description, MaximumDescriptionLength);
				}
			}
			else
			{
				ReadOnlySpan<char> variableType = text.AsSpan().Trim();
				entry.VariableType = variableType.IsEmpty ? null : Truncate(variableType, MaximumVariableTypeLength);
			}

			_field = Field.None;
			_firstText = null;
			_text = null;
		}

		private enum Field
		{
			None,
			Description,
			VariableType
		}
	}

	private sealed class Entry(int index, int? parentIndex, int depth, int xmlDepth)
	{
		internal int Index { get; } = index;
		internal int? ParentIndex { get; } = parentIndex;
		internal int Depth { get; } = depth;
		internal int XmlDepth { get; } = xmlDepth;
		internal bool ChildrenSeen
		{
			get; set;
		}

		internal bool ChildrenOpen
		{
			get; set;
		}
		internal bool HasDescription
		{
			get; set;
		}
		internal bool HasVariableType
		{
			get; set;
		}
		internal bool Matches
		{
			get; set;
		}
		internal string Description { get; set; } = string.Empty;
		internal string? VariableType
		{
			get; set;
		}
	}

	private sealed record PendingRecord(Entry Entry, Entry[] Ancestors)
	{
		internal CheatTableRecord ToRecord()
		{
			string[] descriptions =
				[.. Ancestors.Select(static ancestor => Truncate(ancestor.Description.AsSpan(), MaximumAncestorLength))];
			return new CheatTableRecord(Entry.Index, Entry.ParentIndex, Entry.Depth, Entry.Description, Entry.VariableType,
				descriptions);
		}
	}
}
