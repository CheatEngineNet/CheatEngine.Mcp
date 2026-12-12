using CheatEngine.Mcp.Core.Contract;

using ModelContextProtocol;

namespace CheatEngine.Mcp.Hosting.Gateway;

/// <summary>Classifies a routed backend forward without choosing its tool or resource response shape.</summary>
internal static class GatewayForwardingPolicy
{
	/// <summary>Creates the caller-linked deadline used for one backend operation.</summary>
	internal static GatewayForwardingDeadline CreateDeadline(TimeSpan timeout, TimeProvider time,
		CancellationToken callerCancellation)
	{
		return new GatewayForwardingDeadline(timeout, time, callerCancellation);
	}

	/// <summary>
	///     Classifies a failed backend operation. Caller cancellation wins when it races the deadline, so the SDK does
	///     not emit a gateway response for a request the upstream already cancelled.
	/// </summary>
	internal static GatewayForwardingOutcome Classify(Exception exception, CancellationToken callerCancellation,
		CancellationToken deadlineCancellation)
	{
		if (exception is OperationCanceledException && callerCancellation.IsCancellationRequested)
		{
			return new GatewayForwardingOutcome(GatewayForwardingFailureKind.CallerCancelled,
				ToolHostEffect.NotStarted);
		}

		if (exception is OperationCanceledException && deadlineCancellation.IsCancellationRequested)
		{
			return new GatewayForwardingOutcome(GatewayForwardingFailureKind.Timeout, ToolHostEffect.Unknown);
		}

		if (exception is McpProtocolException)
		{
			return new GatewayForwardingOutcome(GatewayForwardingFailureKind.BackendProtocol,
				ToolHostEffect.NotStarted);
		}

		ToolHostEffect effect = exception is HttpRequestException http && BackendHttp.NeverReachedBackend(http)
			? ToolHostEffect.NotStarted
			: ToolHostEffect.Unknown;
		return new GatewayForwardingOutcome(GatewayForwardingFailureKind.TransportFailure, effect);
	}
}

/// <summary>Owns the entire backend operation's timer and its link to upstream cancellation.</summary>
internal sealed class GatewayForwardingDeadline : IDisposable
{
	private readonly CancellationTokenSource _expiration;
	private readonly CancellationTokenSource _linked;

	internal GatewayForwardingDeadline(TimeSpan timeout, TimeProvider time, CancellationToken callerCancellation)
	{
		_expiration = new CancellationTokenSource(timeout, time);
		_linked = CancellationTokenSource.CreateLinkedTokenSource(callerCancellation, _expiration.Token);
	}

	internal CancellationToken Token => _linked.Token;

	internal bool IsCancellationRequested => _linked.IsCancellationRequested;

	public void Dispose()
	{
		_linked.Dispose();
		_expiration.Dispose();
	}
}

/// <summary>The shared forwarding outcome that each route projects into its own protocol response.</summary>
internal readonly record struct GatewayForwardingOutcome(GatewayForwardingFailureKind Kind, ToolHostEffect HostEffect);

/// <summary>The failure classes common to tool calls and resource reads.</summary>
internal enum GatewayForwardingFailureKind
{
	CallerCancelled,
	Timeout,
	BackendProtocol,
	TransportFailure
}
