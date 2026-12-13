namespace CheatEngine.Mcp.Tests.LiveQualification;

public sealed class LiveSymbolSourceProcessLauncherTests
{
	[Fact]
	public void LaunchForAdapterTest_ValidRequest_CreatesAssignsThenResumesBeforeJobCleanup()
	{
		RecordingNativeAdapter native = new();
		LiveSymbolSourceProcessLauncher launcher = new(native);

		using LiveSymbolSourceProcessJobReceipt receipt = launcher.LaunchForAdapterTest(Request());

		Assert.Equal(42, receipt.ProcessId);
		Assert.Equal(["create", "job", "configure", "assign", "resume", "thread-dispose"], native.Events);
		receipt.Dispose();
		Assert.Equal(["create", "job", "configure", "assign", "resume", "thread-dispose", "job-dispose", "wait",
			"process-dispose"], native.Events);
	}

	[Fact]
	public void LaunchForAdapterTest_AssignFails_TerminatesOnlyNewChildAndClosesJob()
	{
		RecordingNativeAdapter native = new()
		{
			FailAt = "assign"
		};
		LiveSymbolSourceProcessLauncher launcher = new(native);

		Assert.Throws<InvalidOperationException>(() => launcher.LaunchForAdapterTest(Request()));

		Assert.Equal(["create", "job", "configure", "assign", "terminate", "job-dispose", "process-dispose"], native.Events);
	}

	[Fact]
	public void LaunchForAdapterTest_ResumeFails_TerminatesOnlyNewChildAndClosesJob()
	{
		RecordingNativeAdapter native = new()
		{
			FailAt = "resume"
		};
		LiveSymbolSourceProcessLauncher launcher = new(native);

		Assert.Throws<InvalidOperationException>(() => launcher.LaunchForAdapterTest(Request()));

		Assert.Equal(["create", "job", "configure", "assign", "resume", "terminate", "job-dispose", "process-dispose"], native.Events);
	}

	private static LiveSymbolSourceProcessLaunchRequest Request() => new("C:\\private CE\\cheatengine-x86_64.exe",
		"C:\\private CE", ["--named", "Tails says \"hello\""], new Dictionary<string, string>
		{
			["MCP_INSTANCE_NAME"] = "Live Qualification A"
		});

	private sealed class RecordingNativeAdapter : ILiveSymbolSourceProcessNativeAdapter
	{
		internal List<string> Events { get; } = [];
		internal string? FailAt
		{
			get; init;
		}

		ILiveSymbolSourceCreatedProcess ILiveSymbolSourceProcessNativeAdapter.CreateSuspended(LiveSymbolSourceProcessLaunchRequest request)
		{
			Events.Add("create");
			ThrowIfRequested("create");
			return new RecordingProcess(42, Events);
		}

		ILiveSymbolSourceProcessJob ILiveSymbolSourceProcessNativeAdapter.CreateJob()
		{
			Events.Add("job");
			ThrowIfRequested("job");
			return new RecordingJob(Events);
		}

		void ILiveSymbolSourceProcessNativeAdapter.ConfigureKillOnClose(ILiveSymbolSourceProcessJob job)
		{
			Events.Add("configure");
			ThrowIfRequested("configure");
		}

		void ILiveSymbolSourceProcessNativeAdapter.AssignProcessToJob(ILiveSymbolSourceProcessJob job, ILiveSymbolSourceCreatedProcess process)
		{
			Events.Add("assign");
			ThrowIfRequested("assign");
		}

		void ILiveSymbolSourceProcessNativeAdapter.Resume(ILiveSymbolSourceCreatedProcess process)
		{
			Events.Add("resume");
			ThrowIfRequested("resume");
		}

		void ILiveSymbolSourceProcessNativeAdapter.Terminate(ILiveSymbolSourceCreatedProcess process) => Events.Add("terminate");

		void ILiveSymbolSourceProcessNativeAdapter.WaitForExit(ILiveSymbolSourceCreatedProcess process) => Events.Add("wait");

		private void ThrowIfRequested(string operation)
		{
			if (FailAt == operation)
			{
				throw new InvalidOperationException(operation);
			}
		}
	}

	private sealed class RecordingProcess(int processId, List<string> events) : ILiveSymbolSourceCreatedProcess
	{
		public int ProcessId { get; } = processId;

		void ILiveSymbolSourceCreatedProcess.DisposeThread() => events.Add("thread-dispose");
		public void Dispose() => events.Add("process-dispose");
	}

	private sealed class RecordingJob(List<string> events) : ILiveSymbolSourceProcessJob
	{
		public void Dispose() => events.Add("job-dispose");
	}
}
