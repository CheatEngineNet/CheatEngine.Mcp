using System.Globalization;
using System.Text;

using CheatEngine.Mcp.Core.Files;
using CheatEngine.Mcp.Core.Tables;
using CheatEngine.Mcp.Tests.Support;

namespace CheatEngine.Mcp.Tests.Core;

public sealed class CheatTableRecordReaderTests
{
	[Fact]
	public void Read_NestedEntriesAcrossPages_PreservesOrderAndAncestorContext()
	{
		using McpFileScratch scratch = new();
		using HeldFile file = Open(scratch, "table.xml", """
			<CheatTable>
			  <Files><CheatEntries><CheatEntry><Description>Not a record</Description></CheatEntry></CheatEntries></Files>
			  <CheatEntries>
			    <CheatEntry>
			      <CheatEntries>
			        <CheatEntry>
			          <Description>"Duplicate"</Description>
			          <VariableType>Float</VariableType>
			          <CheatEntries><CheatEntry /></CheatEntries>
			        </CheatEntry>
			      </CheatEntries>
			      <Description>"Parent"</Description>
			      <Extra><CheatEntries><CheatEntry><Description>Ignored</Description></CheatEntry></CheatEntries></Extra>
			    </CheatEntry>
			    <CheatEntry><Description>Duplicate</Description><VariableType /></CheatEntry>
			  </CheatEntries>
			</CheatTable>
			""");

		CancellationToken token = TestContext.Current.CancellationToken;
		CheatTableRecordPage first = CheatTableRecordReader.Read(file, 0, 2, null, token);
		CheatTableRecordPage second = CheatTableRecordReader.Read(file, 2, 2, null, token);

		Assert.Equal(CheatTableFormat.Xml, first.Format);
		Assert.Equal((4, 2), (first.Total, first.NextOffset));
		Assert.Equal(4, second.Total);
		Assert.Null(second.NextOffset);
		Assert.Collection(first.Records,
			row =>
			{
				Assert.Equal(0, row.Index);
				Assert.Null(row.ParentIndex);
				Assert.Equal("Parent", row.Description);
				Assert.Null(row.VariableType);
				Assert.Empty(row.AncestorDescriptions);
			},
			row =>
			{
				Assert.Equal((1, 0, 1, "Duplicate", "Float"),
					(row.Index, row.ParentIndex, row.Depth, row.Description, row.VariableType));
				Assert.Equal(["Parent"], row.AncestorDescriptions);
			});
		Assert.Collection(second.Records,
			row =>
			{
				Assert.Equal((2, 1, 2, ""), (row.Index, row.ParentIndex, row.Depth, row.Description));
				Assert.Equal(["Parent", "Duplicate"], row.AncestorDescriptions);
			},
			row =>
			{
				Assert.Equal(3, row.Index);
				Assert.Null(row.ParentIndex);
				Assert.Equal("Duplicate", row.Description);
				Assert.Null(row.VariableType);
				Assert.Empty(row.AncestorDescriptions);
			});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Read_DuplicateEntryContainers_ReadsOnlyFirstForEachParent(bool emptyFirstRoot)
	{
		const string root = """
			<CheatEntries>
			  <CheatEntry>
			    <Description>Parent</Description>
			    <CheatEntries><CheatEntry><Description>Child</Description></CheatEntry></CheatEntries>
			    <CheatEntries><CheatEntry><Description>Ignored duplicate</Description></CheatEntry></CheatEntries>
			  </CheatEntry>
			  <CheatEntry>
			    <Description>Empty parent</Description>
			    <CheatEntries />
			    <CheatEntries><CheatEntry><Description>Ignored after empty</Description></CheatEntry></CheatEntries>
			  </CheatEntry>
			</CheatEntries>
			""";
		string firstRoot = emptyFirstRoot ? "<CheatEntries />" : root;
		using McpFileScratch scratch = new();
		using HeldFile file = Open(scratch, "table.xml", $"<CheatTable>{firstRoot}{root}</CheatTable>");

		CheatTableRecordPage page = CheatTableRecordReader.Read(file, 0, 10, null, TestContext.Current.CancellationToken);

		string[] descriptions = emptyFirstRoot ? [] : ["Parent", "Child", "Empty parent"];
		Assert.Equal(descriptions.Length, page.Total);
		Assert.Equal(descriptions, page.Records.Select(static row => row.Description));
		Assert.Null(page.NextOffset);
	}

	[Fact]
	public void Read_DescriptionContainsMarkup_PreservesLiteralTextWhenFiltering()
	{
		using McpFileScratch scratch = new();
		using HeldFile file = Open(scratch, "table.xml", """
			<CheatTable>
			  <CheatEntries>
			    <CheatEntry><Description xml:space="preserve">  Blue <b>Widget</b>  </Description></CheatEntry>
			  </CheatEntries>
			</CheatTable>
			""");

		CheatTableRecordPage page = CheatTableRecordReader.Read(file, 0, 1, "  BLUE WIDGET  ",
			TestContext.Current.CancellationToken);

		Assert.Equal(1, page.Total);
		Assert.Equal("  Blue Widget  ", Assert.Single(page.Records).Description);
	}

	[Fact]
	public void Read_LiteralDescriptionFilter_PagesMatchesInSavedOrder()
	{
		using McpFileScratch scratch = new();
		using HeldFile file = Open(scratch, "table.xml", """
			<CheatTable>
			  <CheatEntries>
			    <CheatEntry><Description>Unrelated</Description></CheatEntry>
			    <CheatEntry>
			      <CheatEntries>
			        <CheatEntry><Description>needle&amp;<![CDATA[match child]]></Description></CheatEntry>
			        <CheatEntry><Description>Nonmatching sibling</Description></CheatEntry>
			      </CheatEntries>
			      <Description>"NEEDLE&amp;MATCH parent"</Description>
			    </CheatEntry>
			  </CheatEntries>
			</CheatTable>
			""");

		CancellationToken token = TestContext.Current.CancellationToken;
		CheatTableRecordPage first = CheatTableRecordReader.Read(file, 0, 1, "needle&match", token);
		CheatTableRecordPage second = CheatTableRecordReader.Read(file, 1, 1, "needle&match", token);
		CheatTableRecordPage pastEnd = CheatTableRecordReader.Read(file, int.MaxValue, 1, "needle&match", token);

		Assert.Equal((2, 1), (first.Total, first.NextOffset));
		CheatTableRecord parent = Assert.Single(first.Records);
		Assert.Equal((1, "NEEDLE&MATCH parent"), (parent.Index, parent.Description));
		Assert.Equal(2, second.Total);
		Assert.Null(second.NextOffset);
		CheatTableRecord child = Assert.Single(second.Records);
		Assert.Equal((2, 1, "needle&match child"), (child.Index, child.ParentIndex, child.Description));
		Assert.Equal(["NEEDLE&MATCH parent"], child.AncestorDescriptions);
		Assert.Equal(2, pastEnd.Total);
		Assert.Empty(pastEnd.Records);
		Assert.Null(pastEnd.NextOffset);
	}

	[Fact]
	public void Read_DeepEntriesAndLongFields_BoundsOutputWithoutTruncatingSearch()
	{
		using McpFileScratch scratch = new();
		StringBuilder xml = new("<CheatTable><CheatEntries>");
		string ancestorTail = new string('a', 124) + "🚀";
		for (int index = 0; index < 12; index++)
		{
			xml.Append(CultureInfo.InvariantCulture,
				$"<CheatEntry><Description>P{index:00}{ancestorTail}</Description><CheatEntries>");
		}

		string label = new('x', 255);
		string type = new('T', 63);
		xml.Append(CultureInfo.InvariantCulture,
			$"<CheatEntry><Description>{label}🚀tail</Description><VariableType>{type}🚀</VariableType></CheatEntry>");
		for (int index = 0; index < 12; index++)
		{
			xml.Append("</CheatEntries></CheatEntry>");
		}

		xml.Append("</CheatEntries></CheatTable>");
		using HeldFile file = Open(scratch, "table.xml", xml.ToString());

		CheatTableRecordPage page = CheatTableRecordReader.Read(file, 0, 1, "TAIL", TestContext.Current.CancellationToken);

		Assert.Equal(1, page.Total);
		CheatTableRecord leaf = Assert.Single(page.Records);
		Assert.Equal((12, 11, 12, label, type),
			(leaf.Index, leaf.ParentIndex, leaf.Depth, leaf.Description, leaf.VariableType));
		Assert.Equal(8, leaf.AncestorDescriptions.Count);
		Assert.Equal(
			Enumerable.Range(4, 8).Select(index => $"P{index:00}" + new string('a', 124)),
			leaf.AncestorDescriptions);
	}

	[Fact]
	public void Read_ValidXmlWithoutMatches_ReturnsAnExactEmptyPage()
	{
		using McpFileScratch scratch = new();
		using HeldFile file = Open(scratch, "table.xml", "<CheatTable><CheatEntries><CheatEntry /></CheatEntries></CheatTable>");

		CheatTableRecordPage page =
			CheatTableRecordReader.Read(file, 0, 1, "missing", TestContext.Current.CancellationToken);

		Assert.Equal(CheatTableFormat.Xml, page.Format);
		Assert.Equal(0, page.Total);
		Assert.Empty(page.Records);
		Assert.Null(page.NextOffset);
	}

	[Theory]
	[InlineData("protected", CheatTableFormat.Protected)]
	[InlineData("trainer", CheatTableFormat.Trainer)]
	[InlineData("obfuscated", CheatTableFormat.Obfuscated)]
	[InlineData("malformed", CheatTableFormat.Unparseable)]
	[InlineData("dtd", CheatTableFormat.Unparseable)]
	[InlineData("oversized", CheatTableFormat.TooLarge)]
	public void Read_OpaqueOrInvalidFile_NeverReturnsPartialRecords(string sample, CheatTableFormat format)
	{
		const string prefix = "<CheatTable><CheatEntries><CheatEntry><Description>Preview</Description></CheatEntry></CheatEntries>";
		(string filename, string content, int maximumBytes) = sample switch
		{
			"protected" => ("table.ct", "Protected", CheatTableInspector.MaximumTableBytes),
			"trainer" => ("table.cetrainer", prefix + "</CheatTable>", CheatTableInspector.MaximumTableBytes),
			"obfuscated" => ("table.xml", "<CheatTable obfuscated=\"1\" />", CheatTableInspector.MaximumTableBytes),
			"malformed" => ("table.xml", prefix + "<Broken>", CheatTableInspector.MaximumTableBytes),
			"dtd" => ("table.xml", "<!DOCTYPE CheatTable>" + prefix + "</CheatTable>", CheatTableInspector.MaximumTableBytes),
			"oversized" => ("table.xml", prefix + "</CheatTable>", 16),
			_ => throw new ArgumentOutOfRangeException(nameof(sample))
		};
		using McpFileScratch scratch = new();
		using HeldFile file = Open(scratch, filename, content, maximumBytes);

		CheatTableRecordPage page = CheatTableRecordReader.Read(file, 0, 1, null, TestContext.Current.CancellationToken);

		Assert.Equal(format, page.Format);
		Assert.Null(page.Total);
		Assert.Empty(page.Records);
		Assert.Null(page.NextOffset);
	}

	private static HeldFile Open(McpFileScratch scratch, string filename, string content,
		int maximumBytes = CheatTableInspector.MaximumTableBytes)
	{
		string path = Path.Combine(scratch.CreateFolder("tables"), filename);
		File.WriteAllText(path, content);
		McpFilePaths paths = new(new McpFileOptions(), Path.Combine(scratch.Root, "registry"),
			Path.Combine(scratch.Root, "data"));
		return paths.OpenRead(path, "table_list_records", maximumBytes);
	}
}
