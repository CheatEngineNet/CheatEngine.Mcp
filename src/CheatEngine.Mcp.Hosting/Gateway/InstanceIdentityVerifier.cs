using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using CheatEngine.Mcp.Hosting.Discovery;

using Microsoft.Extensions.Logging;

namespace CheatEngine.Mcp.Hosting.Gateway;

/// <summary>
///     Confirms, over one authenticated loopback GET, that the backend behind a registry record is the activation the
///     record names. The gateway runs it before every routed call and for every <c>instance_list</c> candidate.
/// </summary>
/// <remarks>
///     It remembers two things: when each id was last verified (<see cref="RecentlyVerified" />, which completion
///     uses), and the identity plus one-way endpoint-and-token fingerprint each backend last confirmed
///     (<see cref="IsConfirmed" />, which the resource list uses). It never retains a raw registry record, endpoint or
///     token. A failed check forgets both.
/// </remarks>
internal sealed partial class InstanceIdentityVerifier(TimeProvider time, ILogger<InstanceIdentityVerifier>? logger = null)
	: IDisposable
{
	// An identity body is a few hundred bytes; a larger reply is not an identity.
	private const int MaximumResponseBytes = 64 * 1024;

	/// <summary>How long one identity check may take.</summary>
	internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

	/// <summary>
	///     How long a successful identity remains useful to completion. Entries older than this are removed on the next
	///     successful verification, even when no completion request arrives.
	/// </summary>
	internal static readonly TimeSpan VerificationWindow = TimeSpan.FromSeconds(10);

	// Instance id to the identity and redacted record fingerprint its backend last confirmed. The confirmation does not
	// expire with the window because an activation's record remains valid until it is withdrawn or republished.
	private readonly ConcurrentDictionary<string, Confirmation> _confirmed = new(StringComparer.Ordinal);

	private readonly HttpClient _http = BackendHttp.CreateClient(MaximumResponseBytes);

	// Instance id to the timestamp of its last successful verification; ids only, never a record or a token.
	private readonly ConcurrentDictionary<string, long> _verified = new(StringComparer.Ordinal);

	public void Dispose()
	{
		_http.Dispose();
	}

	/// <summary>
	///     The instance ids whose identity was confirmed within <paramref name="window" />, ordered; the gateway completes
	///     <c>instanceId</c> from them without probing any backend.
	/// </summary>
	/// <param name="window">How recent a verification must be.</param>
	/// <returns>The ids, never names, endpoints or tokens.</returns>
	internal IReadOnlyList<string> RecentlyVerified(TimeSpan window)
	{
		long now = time.GetTimestamp();
		List<string> recent = [];
		foreach ((string instanceId, long verifiedAt) in _verified)
		{
			if (time.GetElapsedTime(verifiedAt, now) <= window)
			{
				recent.Add(instanceId);
			}
			else
			{
				_verified.TryRemove(new KeyValuePair<string, long>(instanceId, verifiedAt));
			}
		}

		recent.Sort(StringComparer.Ordinal);
		return recent;
	}

	/// <summary>
	///     Whether the backend of this record confirmed exactly its identity (id, activation, process, start time and
	///     plugin version), endpoint and token and no check failed since, however long ago; it never contacts the
	///     backend.
	/// </summary>
	/// <param name="instance">An active registry record.</param>
	/// <returns><see langword="true" /> when the last check of this id confirmed this identity.</returns>
	internal bool IsConfirmed(InstanceDescriptor instance)
	{
		ArgumentNullException.ThrowIfNull(instance);
		return _confirmed.TryGetValue(instance.InstanceId, out Confirmation? confirmation) &&
			   confirmation.Identity == InstanceIdentity.From(instance) &&
			   string.Equals(confirmation.RecordFingerprint, RecordFingerprint(instance), StringComparison.Ordinal);
	}

	/// <summary>Forgets the confirmed identity of every id whose registry record is no longer active.</summary>
	/// <param name="active">The ids of the active registry records.</param>
	/// <param name="readAt">
	///     A timestamp taken before the registry was read: an identity confirmed after it is kept, since its record may
	///     be newer than the read.
	/// </param>
	internal void ForgetInactive(IReadOnlySet<string> active, long readAt)
	{
		ArgumentNullException.ThrowIfNull(active);
		foreach ((string instanceId, Confirmation confirmation) in _confirmed)
		{
			if (!active.Contains(instanceId) && confirmation.ConfirmedAt < readAt)
			{
				_confirmed.TryRemove(new KeyValuePair<string, Confirmation>(instanceId, confirmation));
			}
		}
	}

	/// <summary>Verifies the backend's identity against its registry record.</summary>
	/// <param name="instance">The registry record.</param>
	/// <param name="cancellationToken">The caller's cancellation, which is rethrown as is.</param>
	/// <exception cref="InstanceUnavailableException">The backend is unreachable, refused or reports another identity.</exception>
	internal async Task VerifyAsync(InstanceDescriptor instance, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(instance);
		try
		{
			await VerifyCoreAsync(instance, cancellationToken).ConfigureAwait(false);
		}
		catch (InstanceUnavailableException)
		{
			_verified.TryRemove(instance.InstanceId, out _);
			_confirmed.TryRemove(instance.InstanceId, out _);
			throw;
		}

		long verifiedAt = time.GetTimestamp();
		_verified[instance.InstanceId] = verifiedAt;
		Confirmation current = new(InstanceIdentity.From(instance), RecordFingerprint(instance), verifiedAt);
		bool versionChanged = Confirm(current);
		PruneExpired(verifiedAt);
		if (logger is not null && versionChanged)
		{
			CheckPluginVersion(logger, current.Identity);
		}
	}

	// Only the writer that records a new version reports it. Do not overwrite a fresher confirmation
	// or recreate an entry that a concurrent failed check or registry refresh just invalidated.
	private bool Confirm(Confirmation current)
	{
		string id = current.Identity.InstanceId;
		Confirmation previous = _confirmed.GetOrAdd(id, current);
		if (ReferenceEquals(previous, current))
		{
			return true;
		}

		do
		{
			if (previous.ConfirmedAt > current.ConfirmedAt)
			{
				return false;
			}

			if (_confirmed.TryUpdate(id, current, previous))
			{
				return !string.Equals(previous.Identity.PluginVersion, current.Identity.PluginVersion,
					StringComparison.Ordinal);
			}
		} while (_confirmed.TryGetValue(id, out previous!));

		return false;
	}

	// Compatibility advice only. A matching version does not prove a capability, and a mismatch never
	// redirects the call. Only log parsed version numbers, never arbitrary text from a registry record.
	private static void CheckPluginVersion(ILogger logger, InstanceIdentity identity)
	{
		Version gateway = HostingVersion.AssemblyVersion;
		if (!Version.TryParse(identity.PluginVersion, out Version? plugin))
		{
			LogUnrecognizedVersion(logger, identity.InstanceId, gateway);
		}
		else if (plugin.Major != gateway.Major || plugin.Minor != gateway.Minor ||
				 Math.Max(0, plugin.Build) != gateway.Build || Math.Max(0, plugin.Revision) != gateway.Revision)
		{
			LogVersionMismatch(logger, identity.InstanceId, plugin, gateway);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning,
		Message = "Instance {InstanceId} reports plugin {PluginVersion} while the gateway runs {GatewayVersion}. " +
				  "Use the plugin and gateway from the same release.")]
	private static partial void LogVersionMismatch(ILogger logger, string instanceId, Version pluginVersion,
		Version gatewayVersion);

	[LoggerMessage(Level = LogLevel.Warning,
		Message = "Instance {InstanceId} reports an unrecognized plugin version to gateway {GatewayVersion}. " +
				  "Use the plugin and gateway from the same release.")]
	private static partial void LogUnrecognizedVersion(ILogger logger, string instanceId, Version gatewayVersion);

	/// <summary>
	///     Creates a one-way binding of the credentials and endpoint that were used for a successful identity check. The
	///     cache therefore cannot treat a republished record as confirmed before its new endpoint and token are checked.
	/// </summary>
	private static string RecordFingerprint(InstanceDescriptor instance)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instance.Endpoint + "\n" +
			instance.AccessToken)));
	}

	private void PruneExpired(long now)
	{
		foreach ((string instanceId, long verifiedAt) in _verified)
		{
			if (time.GetElapsedTime(verifiedAt, now) > VerificationWindow)
			{
				_verified.TryRemove(new KeyValuePair<string, long>(instanceId, verifiedAt));
			}
		}
	}

	private async Task VerifyCoreAsync(InstanceDescriptor instance, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(Timeout);
		InstanceIdentity? identity;
		try
		{
			using HttpRequestMessage request = new(HttpMethod.Get, new Uri(new Uri(instance.Endpoint), "instance"));
			request.Headers.Authorization = BackendHttp.Bearer(instance.AccessToken);
			using HttpResponseMessage response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				throw new InstanceUnavailableException(
					$"The instance identity endpoint returned HTTP {(int) response.StatusCode}.");
			}

			identity = await response.Content
				.ReadFromJsonAsync(HostingJsonContext.Default.InstanceIdentity, timeout.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException exception)
		{
			throw new InstanceUnavailableException(
				$"The instance did not confirm its identity within {Timeout.TotalSeconds:0} s.", exception);
		}
		catch (HttpRequestException exception)
		{
			throw new InstanceUnavailableException(BackendHttp.Describe(exception), exception);
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or IOException)
		{
			throw new InstanceUnavailableException("The instance returned an unreadable identity.", exception);
		}

		if (identity is null || identity != InstanceIdentity.From(instance))
		{
			throw new InstanceUnavailableException(
				"The instance identity no longer matches its registry record; the plugin was disabled or restarted.");
		}
	}

	/// <summary>An identity and record fingerprint a backend confirmed.</summary>
	/// <param name="Identity">The confirmed identity, which never carries the endpoint or the token.</param>
	/// <param name="RecordFingerprint">A one-way binding of the confirmed endpoint and token.</param>
	/// <param name="ConfirmedAt">The <see cref="TimeProvider" /> timestamp of the confirmation.</param>
	private sealed record Confirmation(InstanceIdentity Identity, string RecordFingerprint, long ConfirmedAt);
}
