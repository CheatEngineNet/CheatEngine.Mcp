using System.Collections.Concurrent;
using System.Text.Json;

using CheatEngine.Mcp.Core.Contract;
using CheatEngine.Mcp.Core.Jobs;
using CheatEngine.Mcp.Tests.Support;

using KernelPage = CheatEngine.Mcp.Core.Jobs.LuaJobPage;

namespace CheatEngine.Mcp.Tests.Core;

/// <summary>
///     The job registry: atomic <c>MaxJobs</c>, id classification, idempotent stops, TTLs, managed-job cancellation and
///     Lua jobs over canned kernel answers.
/// </summary>
public sealed class JobRegistryTests
{
	private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
	private static readonly long[] LuaItems = [10, 20];
	private static readonly long[] Retained = [3, 4, 5];
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task StartManaged_ConcurrentStarts_NeverExceedMaxJobsAndRefuseTheRestAsBusy()
	{
		StateTestHarness harness = new(new McpExecutionOptions { MaxJobs = 4 });
		ConcurrentBag<ManagedJob<long>> started = [];
		ConcurrentBag<CheatEngineToolException> refused = [];
		TaskCompletionSource allStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int ran = 0;

		Parallel.For(0, 32, _ =>
		{
			try
			{
				started.Add(harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
					async (_, token) =>
					{
						if (Interlocked.Increment(ref ran) == 4)
						{
							allStarted.TrySetResult();
						}
						await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
					}));
			}
			catch (CheatEngineToolException exception)
			{
				refused.Add(exception);
			}
		});

		Assert.Equal(4, started.Count);
		Assert.Equal(28, refused.Count);
		Assert.All(refused, error => Assert.Equal((ToolErrorKind.Busy, ToolHostEffect.NotStarted, true),
			(error.Error.Kind, error.Error.HostEffect, error.Error.Retryable)));
		Assert.Equal(4, harness.Jobs.Count);
		Assert.Equal(4, harness.Resources.Count);
		try
		{
			await allStarted.Task.WaitAsync(Wait, Token);
		}
		finally
		{
			harness.Jobs.Dispose();
		}
		await Task.WhenAll(started.Select(static job => job.Completion)).WaitAsync(Wait, Token);
		Assert.Equal(4, Volatile.Read(ref ran));
		Assert.All(started, job => Assert.Equal(JobState.Cancelled, job.State));
	}

	[Fact]
	public void StartManaged_BeforeRunThrows_RemovesTheUnstartedJob()
	{
		StateTestHarness harness = new();
		int workRuns = 0;

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
			harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
				(_, _) =>
				{
					Interlocked.Increment(ref workRuns);
					return Task.CompletedTask;
				},
				job =>
				{
					Assert.Equal(1, harness.Jobs.Count);
					Assert.Equal(1, harness.Resources.Count);
					throw new InvalidOperationException(job.Id);
				}));

		Assert.StartsWith($"probe-{harness.Jobs.Namespace}-", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, workRuns);
		Assert.Equal(0, harness.Jobs.Count);
		Assert.Equal(0, harness.Resources.Count);
	}

	[Fact]
	public void StartManaged_RegistrationClosed_DoesNotPublishOrStartTheJob()
	{
		StateTestHarness harness = new();
		int workRuns = 0;
		harness.Resources.StopAcceptingTracks();

		Assert.Throws<InvalidOperationException>(() => harness.Jobs.StartManaged<long>("probe",
			TimeSpan.FromSeconds(60), 8, (_, _) =>
			{
				Interlocked.Increment(ref workRuns);
				return Task.CompletedTask;
			}));

		Assert.Equal((0, 0, 0), (harness.Jobs.Count, harness.Resources.Count, workRuns));
	}

	[Fact]
	public async Task StartManaged_TrackWinsBeforeClose_DoesNotStartAfterCleanup()
	{
		StateTestHarness harness = new();
		TaskCompletionSource<bool> registered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<bool> continueStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int workRuns = 0;
		Task<ManagedJob<long>> start = Task.Run(() => harness.Jobs.StartManaged<long>("probe",
			TimeSpan.FromSeconds(60), 8, (_, _) =>
			{
				Interlocked.Increment(ref workRuns);
				return Task.CompletedTask;
			}, _ =>
			{
				registered.TrySetResult(true);
				continueStart.Task.GetAwaiter().GetResult();
			}));

		await registered.Task.WaitAsync(Wait, Token);
		harness.Resources.StopAcceptingTracks();
		ReleaseAllResult cleanup = harness.Resources.ReleaseAll(Token);

		Assert.True(cleanup.IsComplete);
		Assert.Equal((0, 0), (harness.Jobs.Count, harness.Resources.Count));
		continueStart.TrySetResult(true);
		CheatEngineToolException refusal = await Assert.ThrowsAsync<CheatEngineToolException>(async () =>
			await start.WaitAsync(Wait, Token));

		Assert.Equal(ToolErrorKind.Busy, refusal.Error.Kind);
		Assert.Equal(0, workRuns);
		Assert.Equal("probe", Assert.Single(cleanup.Released).Resource.Kind);
	}

	[Fact]
	public void StartLua_RegistrationClosesAfterStart_LeavesTheLuaJobForUnmanagedCleanup()
	{
		StateTestHarness harness = new();
		string? startedId = null;
		harness.Answer(_ => new LuaStateRelease(
			[StateTestHarness.Entry(startedId!, "job", "stopped", false)], null, []));

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() =>
			harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 8,
				StateTestJsonContext.Default.Int64, started =>
				{
					startedId = started.Id;
					// The start callback models CE creating the ledger entry before the HTTP worker registers the handle.
					harness.Resources.StopAcceptingTracks();
				}));

		Assert.Contains("no new resources", failure.Message, StringComparison.Ordinal);
		Assert.Equal((0, 0), (harness.Jobs.Count, harness.Resources.Count));
		ReleaseAllResult cleanup = harness.Resources.ReleaseAll(Token);
		Assert.True(cleanup.IsComplete);
		Assert.Equal(startedId, Assert.Single(cleanup.Released).Resource.Id);
		Assert.Equal("mcp_state_release", Assert.Single(harness.LuaCalls).Operation);
	}

	[Fact]
	public async Task StartManaged_TtlExpiresWithoutAnotherRegistryOperation()
	{
		StateTestHarness harness = new();
		TaskCompletionSource<bool> entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(30), 8,
			async (_, token) =>
			{
				entered.TrySetResult(true);
				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
			});
		await entered.Task.WaitAsync(Wait, Token);

		harness.Time.Advance(TimeSpan.FromSeconds(30));

		await job.Completion.WaitAsync(Wait, Token);
		Assert.Equal(JobState.Expired, job.State);
		Assert.True(job.IsEnded);
		Assert.Equal((0, 0), (harness.Jobs.Count, harness.Resources.Count));
	}

	[Fact]
	public async Task StartManaged_TtlExpiryWinsWhenWorkIgnoresCancellationUntilItReturns()
	{
		StateTestHarness harness = new();
		TaskCompletionSource<bool> entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<bool> finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(30), 8,
			async (_, _) =>
			{
				entered.TrySetResult(true);
				await finish.Task.ConfigureAwait(false);
			});
		await entered.Task.WaitAsync(Wait, Token);

		harness.Time.Advance(TimeSpan.FromSeconds(30));
		finish.TrySetResult(true);

		await job.Completion.WaitAsync(Wait, Token);
		Assert.Equal(JobState.Expired, job.State);
		Assert.True(job.IsEnded);
		Assert.Equal((0, 0), (harness.Jobs.Count, harness.Resources.Count));
	}

	[Fact]
	public async Task Get_JobIds_ClassifyMalformedMismatchedForeignAndUnknownIds()
	{
		StateTestHarness harness = new();
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			static (_, _) => Task.CompletedTask);
		await job.Completion.WaitAsync(Wait, Token);
		string own = harness.Jobs.Namespace;

		Assert.Equal($"probe-{own}-1", job.Id);
		Assert.Same(job, harness.Jobs.Get<ManagedJob<long>>(job.Id, "probe"));
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => harness.Jobs.Get("probe-1")).Kind);
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => harness.Jobs.Get("Probe-abc-1")).Kind);
		Assert.Equal(ToolErrorKind.InvalidArgument,
			Refusal(() => harness.Jobs.Get<ManagedJob<long>>(job.Id, "capture")).Kind);
		ToolError foreign = Refusal(() => harness.Jobs.Get("probe-0badf00d-1"));
		Assert.Equal(ToolErrorKind.NotFound, foreign.Kind);
		Assert.Contains("earlier plugin activation", foreign.Message, StringComparison.Ordinal);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Get($"probe-{own}-2")).Kind);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Stop($"probe-{own}-2", Token)).Kind);
		Assert.Equal("jobId", Refusal(() => harness.Jobs.Get("x")).Details!.Value.GetProperty("parameter").GetString());
	}

	[Fact]
	public async Task Stop_RunningManagedJob_StopsItDiscardsItemsAndARepeatedStopIsAlreadyReleased()
	{
		StateTestHarness harness = new(onMainThread: false);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			static async (writer, token) =>
			{
				writer.Add(1);
				await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
			});
		SpinWait.SpinUntil(() => job.GetStatus().Total == 1, Wait);

		JobStopResult stopped = harness.Jobs.Stop(job.Id, Token);

		Assert.Equal((job.Id, true, false), (stopped.JobId, stopped.Released, stopped.AlreadyReleased));
		Assert.Equal(JobState.Stopped, job.State);
		Assert.Equal(0, harness.Resources.Count);
		ToolError poll = Refusal(() => job.Poll(0, 10));
		Assert.Equal(ToolErrorKind.NotFound, poll.Kind);
		Assert.Contains("was stopped", poll.Message, StringComparison.Ordinal);
		Assert.Equal((true, true), (harness.Jobs.Stop(job.Id, Token).Released,
			harness.Jobs.Stop(job.Id, Token).AlreadyReleased));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Stop_AlreadyCancelled_LeavesTheManagedJobUnchangedAndPollable(bool completed)
	{
		StateTestHarness harness = new(onMainThread: false);
		TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 1,
			async (writer, token) =>
			{
				writer.Add(7);
				ready.SetResult();
				if (!completed)
				{
					await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
				}
			});
		try
		{
			await (completed ? job.Completion : ready.Task).WaitAsync(Wait, Token);
			CancellationToken cancelled = new(true);
			OperationCanceledException refusal = Assert.Throws<OperationCanceledException>(
				() => harness.Jobs.Stop(job.Id, cancelled));

			Assert.Equal(cancelled, refusal.CancellationToken);
			Assert.Same(job, harness.Jobs.Get(job.Id));
			Assert.Equal(completed ? JobState.Completed : JobState.Running, job.State);
			Assert.Equal(7, Assert.Single(job.Poll(0, 1).Items));
		}
		finally
		{
			harness.Jobs.Dispose();
			await job.Completion.WaitAsync(Wait, Token);
		}
	}

	[Fact]
	public async Task Stop_RequestCancelledAfterStopSignal_PreservesThePendingEffectUntilTheWorkerEnds()
	{
		StateTestHarness harness = new(onMainThread: false);
		using CancellationTokenSource request = new();
		TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource signalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 1,
			async (_, token) =>
			{
				ready.SetResult();
				try
				{
					await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
				}
				finally
				{
					request.Cancel();
					signalled.SetResult();
					await finish.Task.WaitAsync(Wait, Token).ConfigureAwait(false);
				}
			});
		try
		{
			await ready.Task.WaitAsync(Wait, Token);
			ToolError pending = Refusal(() => harness.Jobs.Stop(job.Id, request.Token));
			await signalled.Task.WaitAsync(Wait, Token);

			Assert.True(request.IsCancellationRequested);
			Assert.Equal((ToolErrorKind.PartialEffect, ToolHostEffect.Started, true),
				(pending.Kind, pending.HostEffect, pending.Retryable));
			Assert.Equal(JobState.Stopping, job.State);
			Assert.Equal(1, harness.Resources.Count);
		}
		finally
		{
			finish.TrySetResult();
			await job.Completion.WaitAsync(Wait, Token);
		}

		Assert.Equal(JobState.Stopped, job.State);
		Assert.True(harness.Jobs.Stop(job.Id, Token).AlreadyReleased);
		Assert.Equal(0, harness.Resources.Count);
	}

	[Fact]
	public async Task Stop_OnCheatEngineMainThread_NeverWaitsAndReportsARetryableStop()
	{
		StateTestHarness harness = new(onMainThread: true);
		using SemaphoreSlim gate = new(0);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			async (_, token) =>
			{
				try
				{
					entered.TrySetResult();
					await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
				}
				finally
				{
					await gate.WaitAsync(Wait, Token).ConfigureAwait(false);
				}
			});
		await entered.Task.WaitAsync(Wait, Token);

		CheatEngineToolException pending =
			Assert.Throws<CheatEngineToolException>(() => harness.Jobs.Stop(job.Id, Token));

		Assert.Equal((ToolErrorKind.PartialEffect, true), (pending.Error.Kind, pending.Error.Retryable));
		Assert.Equal("stop_pending",
			pending.Error.Details!.Value.GetProperty("release").GetProperty("kind").GetString());
		Assert.Equal(JobState.Stopping, job.State);
		Assert.Equal(1, harness.Resources.Count);
		gate.Release();
		await job.Completion.WaitAsync(Wait, Token);
		Assert.Equal(JobState.Stopped, job.State);
		Assert.True(harness.Jobs.Stop(job.Id, Token).AlreadyReleased);
		Assert.Equal(0, harness.Resources.Count);
	}

	[Fact]
	public async Task Stop_RecentJobAtTombstoneCapacity_RemainsIdempotent()
	{
		StateTestHarness harness = new();
		ManagedJob<long>? first = null;
		ManagedJob<long>? latest = null;
		for (int index = 0; index <= JobRegistry.MaximumTombstones; index++)
		{
			ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
				static (_, _) => Task.CompletedTask);
			await job.Completion.WaitAsync(Wait, Token);
			Assert.True(harness.Jobs.Stop(job.Id, Token).Released);
			first ??= job;
			latest = job;
		}

		ManagedJob<long> oldest = Assert.IsType<ManagedJob<long>>(first);
		ManagedJob<long> mostRecent = Assert.IsType<ManagedJob<long>>(latest);
		Assert.True(harness.Jobs.Stop(mostRecent.Id, Token).AlreadyReleased);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Stop(oldest.Id, Token)).Kind);
	}

	[Fact]
	public async Task Stop_ExpiredTombstoneThenCapacity_EvictsTheOldestFreshStop()
	{
		StateTestHarness harness = new();
		ManagedJob<long> expired = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(1), 8,
			static (_, _) => Task.CompletedTask);
		await expired.Completion.WaitAsync(Wait, Token);
		Assert.True(harness.Jobs.Stop(expired.Id, Token).Released);
		harness.Time.Advance(TimeSpan.FromSeconds(2));
		Assert.Equal(0, harness.Jobs.Count);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Stop(expired.Id, Token)).Kind);

		ManagedJob<long>? firstFresh = null;
		ManagedJob<long>? latestFresh = null;
		for (int index = 0; index <= JobRegistry.MaximumTombstones; index++)
		{
			ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
				static (_, _) => Task.CompletedTask);
			await job.Completion.WaitAsync(Wait, Token);
			Assert.True(harness.Jobs.Stop(job.Id, Token).Released);
			firstFresh ??= job;
			latestFresh = job;
		}

		ManagedJob<long> oldestFresh = Assert.IsType<ManagedJob<long>>(firstFresh);
		ManagedJob<long> mostRecent = Assert.IsType<ManagedJob<long>>(latestFresh);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Stop(oldestFresh.Id, Token)).Kind);
		Assert.True(harness.Jobs.Stop(mostRecent.Id, Token).AlreadyReleased);
	}

	[Fact]
	public async Task Stop_FinishedJob_SucceedsAsAlreadyReleasedAndDiscardsItsItems()
	{
		StateTestHarness harness = new();
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			static (writer, _) =>
			{
				writer.Add(7);
				return Task.CompletedTask;
			});
		await job.Completion.WaitAsync(Wait, Token);
		Assert.Equal(JobState.Completed, job.State);
		harness.Resources.EnsureCanChangeTarget(new TargetTransition(1, 2), Token);

		JobStopResult stopped = harness.Jobs.Stop(job.Id, Token);

		Assert.True(stopped.AlreadyReleased);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => job.Poll(0, 1)).Kind);
	}

	[Fact]
	public async Task Poll_WorkerFinishesDuringClockRead_IncludesTheFinalItemAndMatchingProgress()
	{
		PollClock clock = new();
		JobStart start = new("probe-0badf00d-1", "0badf00d", "probe", TimeSpan.FromSeconds(60), 1,
			clock.GetUtcNow());
		ManagedJob<long> job = new(start, clock);
		TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using ManualResetEventSlim completed = new();
		Assert.True(job.Run(async (writer, token) =>
		{
			writer.Add(1);
			writer.Progress(1, 2);
			await finish.Task.WaitAsync(Wait, token).ConfigureAwait(false);
			writer.Add(2);
			writer.Progress(2, 2);
		}, _ => completed.Set(), Token));
		// Previously the clock was read after copying the page but before sampling the status.
		clock.OnRead = () =>
		{
			finish.SetResult();
			Assert.True(completed.Wait(Wait, Token));
		};

		JobPoll<long> page = job.Poll(0, 1);
		await job.Completion.WaitAsync(Wait, Token);

		Assert.Equal(2, Assert.Single(page.Items));
		Assert.Equal((2L, 2L, false, 1L), (page.FirstSequence, page.NextAfterSequence, page.More, page.Dropped));
		Assert.Equal((JobState.Completed, 1L, 2L, page.Dropped),
			(page.Job.State, page.Job.Buffered, page.Job.Total, page.Job.Dropped));
		Assert.Equal((2L, 2L), (page.Job.ProgressDone, page.Job.ProgressTotal));
	}

	[Fact]
	public async Task Poll_ManagedJob_IsNonConsumingIdempotentAndReportsEvictions()
	{
		StateTestHarness harness = new();
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 3,
			static (writer, _) =>
			{
				for (long item = 1; item <= 5; item++)
				{
					writer.Add(item);
				}

				writer.Progress(5, 5);
				return Task.CompletedTask;
			});
		await job.Completion.WaitAsync(Wait, Token);

		JobPoll<long> page = job.Poll(0, 10);

		Assert.Equal(Retained, page.Items);
		Assert.Equal((3L, 5L, false, 2L), (page.FirstSequence, page.NextAfterSequence, page.More, page.Dropped));
		Assert.Equal((JobState.Completed, 3L, 5L, 5L), (page.Job.State, page.Job.Buffered, page.Job.Total,
			page.Job.ProgressDone!.Value));
		Assert.Equal(page.Items, job.Poll(0, 10).Items);
		Assert.Equal(harness.Time.GetUtcNow(), page.Job.CreatedUtc);
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => job.Poll(6, 1)).Kind);
	}

	[Fact]
	public async Task Ttl_EndedTimeToLive_MakesTheJobUnknownAndForgetsItsResource()
	{
		StateTestHarness harness = new();
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(30), 8,
			static (_, _) => Task.CompletedTask);
		await job.Completion.WaitAsync(Wait, Token);
		harness.Time.Advance(TimeSpan.FromSeconds(29));
		Assert.Same(job, harness.Jobs.Get(job.Id));
		Assert.Equal(1000L, job.GetStatus().ExpiresInMs);

		harness.Time.Advance(TimeSpan.FromSeconds(1));

		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Get(job.Id)).Kind);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Stop(job.Id, Token)).Kind);
		Assert.Equal(0, harness.Resources.Count);
		Assert.Equal(0, harness.Jobs.Count);
	}

	[Fact]
	public void ResolveLimits_CallerValues_UseDefaultsAndCaps()
	{
		StateTestHarness harness = new(new McpExecutionOptions { JobMaxTtlSeconds = 60, JobBufferLimit = 100 });

		Assert.Equal(TimeSpan.FromSeconds(60), harness.Jobs.ResolveTimeToLive(null));
		Assert.Equal(TimeSpan.FromSeconds(10), harness.Jobs.ResolveTimeToLive(10));
		Assert.Equal("lifetimeSeconds", Refusal(() => harness.Jobs.ResolveTimeToLive(61)).Details!.Value
			.GetProperty("parameter").GetString());
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => harness.Jobs.ResolveTimeToLive(0)).Kind);
		Assert.Equal(100, harness.Jobs.ResolveBufferLimit(null));
		Assert.Equal(ToolErrorKind.InvalidArgument,
			Refusal(() => harness.Jobs.ResolveBufferLimit(101, "maximumHits")).Kind);
		Assert.Equal(TimeSpan.FromSeconds(120), new StateTestHarness().Jobs.ResolveTimeToLive(null));
		Assert.Equal(ToolErrorKind.InvalidArgument,
			Refusal(() => new StateTestHarness().Jobs.ResolveTimeToLive(301)).Kind);
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => JobRegistry.ValidatePoll(-1, 1)).Kind);
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => JobRegistry.ValidatePoll(0, 0)).Kind);
		Assert.Equal(ToolErrorKind.InvalidArgument,
			Refusal(() => JobRegistry.ValidatePoll(0, JobRegistry.MaximumPollItems + 1)).Kind);
		Assert.Throws<ArgumentOutOfRangeException>(() => harness.Jobs.StartManaged<long>("probe",
			TimeSpan.FromSeconds(61), 8, static (_, _) => Task.CompletedTask));
	}

	[Fact]
	public async Task ManagedJob_ActivationStopping_EndsTheJobAsCancelled()
	{
		StateTestHarness harness = new();
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			static (_, token) => Task.Delay(Timeout.Infinite, token));

		harness.Stopping.Cancel();

		await job.Completion.WaitAsync(Wait, Token);
		Assert.Equal(JobState.Cancelled, job.State);
		Assert.False(job.HoldsHostState);
		harness.Resources.EnsureCanChangeTarget(new TargetTransition(1, 2), Token);
	}

	[Theory]
	[InlineData("fault", JobState.Failed, ManagedJob<long>.UnexpectedMessage)]
	[InlineData("contract", JobState.Failed, "The map is gone.")]
	[InlineData("target", JobState.TargetChanged, "The process changed.")]
	[InlineData("stopping", JobState.Cancelled, "The activation is stopping.")]
	[InlineData("disposed", JobState.Cancelled, ManagedJob<long>.ActivationEndedMessage)]
	public async Task ManagedJob_WorkFailure_EndsWithACallerSafeStateAndMessage(string failure, JobState state,
		string message)
	{
		StateTestHarness harness = new();
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			(_, _) => throw Failure(failure));

		await job.Completion.WaitAsync(Wait, Token);

		Assert.Equal((state, message), (job.State, job.Error));
		Assert.Equal(message, job.GetStatus().Error);
		Assert.Equal(state is JobState.Cancelled ? 0 : 1, harness.Jobs.Count);
	}

	[Fact]
	public async Task ReleaseAll_RunningManagedJob_IsStopPendingUntilItsWorkEnds()
	{
		StateTestHarness harness = new(withLedger: false);
		using SemaphoreSlim gate = new(0);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ManagedJob<long> job = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			async (_, token) =>
			{
				entered.SetResult();
				try
				{
					await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
				}
				finally
				{
					await gate.WaitAsync(Wait, Token).ConfigureAwait(false);
				}
			});
		await entered.Task.WaitAsync(Wait, Token);
		Assert.Equal(TargetResourceState.Active, Assert.Single(harness.Resources.List()).State);

		ReleaseAllResult pending = harness.Resources.ReleaseAll(Token);

		Assert.Equal((ResourceReleaseKind.StopPending, true),
			(pending.Failed!.Release.Kind, pending.Failed.Release.IsRetryable));
		Assert.Equal(TargetResourceState.StopPending, Assert.Single(pending.Remaining).State);
		gate.Release();
		await job.Completion.WaitAsync(Wait, Token);
		Assert.True(harness.Resources.ReleaseAll(Token).IsComplete);
		Assert.Equal(0, harness.Jobs.Count);
		Assert.True(harness.Jobs.Stop(job.Id, Token).AlreadyReleased);
	}

	[Fact]
	public void StartLua_StartFailsAfterArming_ReleasesLuaStateAndPreservesTheOriginalFailure()
	{
		StateTestHarness harness = new(new McpExecutionOptions { MaxJobs = 1 });
		harness.Answer<LuaJobStop>(_ => new LuaJobStop(true, true, true, "stopped"));

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() =>
			harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 8,
				StateTestJsonContext.Default.Int64, _ =>
				{
					harness.Stopping.Cancel();
					throw new InvalidOperationException("start failed");
				}));

		Assert.Equal("start failed", failure.Message);
		Assert.Equal("mcp_job_stop", Assert.Single(harness.LuaCalls).Operation);
		Assert.Equal((0, 0), (harness.Jobs.Count, harness.Resources.Count));
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 8,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		Assert.Equal($"capture-{harness.Jobs.Namespace}-2", job.Id);
		Assert.Throws<InvalidOperationException>(() => new StateTestHarness(withLedger: false).Jobs.StartLua("capture",
			TimeSpan.FromSeconds(60), 8, StateTestJsonContext.Default.Int64, static _ =>
			{
			}));
	}

	[Fact]
	public void LuaJob_Poll_TypesItemsInOneDispatchAndKeepsTheManagedStartTime()
	{
		StateTestHarness harness = new();
		JobStart? reserved = null;
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, start => reserved = start);
		harness.Answer(source =>
		{
			Assert.Contains($"\"{job.Id}\"", source, StringComparison.Ordinal);
			return new KernelPage(new JobStatus(job.Id, "capture", JobState.Running, 5, 59995, 2, 2, 0),
				[Json("10"), Json("20")], 1, 2, false, 0);
		});
		int before = harness.Dispatches;

		JobPoll<long> page = job.Poll(0, 10, Token);

		Assert.Equal(LuaItems, page.Items);
		Assert.Equal((1L, 2L, false, 0L), (page.FirstSequence, page.NextAfterSequence, page.More, page.Dropped));
		Assert.Equal(job.CreatedUtc, page.Job.CreatedUtc);
		Assert.Equal(before + 1, harness.Dispatches);
		Assert.Equal("job_poll", harness.LuaCalls.Last().Operation);
		Assert.Equal((job.Id, harness.Jobs.Namespace, 16, 60000),
			(reserved!.Id, reserved.Namespace, reserved.BufferLimit, reserved.TimeToLiveMilliseconds));
		Assert.Equal(ToolErrorKind.InvalidArgument, Refusal(() => job.Poll(-1, 10, Token)).Kind);
		Assert.Equal(before + 1, harness.Dispatches);
	}

	[Fact]
	public void LuaJob_BrokenItem_IsAnInternalContractViolationWithACompletedEffect()
	{
		StateTestHarness harness = new();
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		harness.Answer(_ => new KernelPage(new JobStatus(job.Id, "capture", JobState.Running, 5, 1, 1, 1, 0),
			[Json("\"text\"")], 1, 1, false, 0));

		ToolError error = Refusal(() => job.Poll(0, 10, Token));

		Assert.Equal((ToolErrorKind.Internal, ToolHostEffect.Completed), (error.Kind, error.HostEffect));
	}

	[Fact]
	public void LuaJob_Stop_ReleasesTheKernelJobAndARepeatedStopIsAlreadyReleased()
	{
		StateTestHarness harness = new();
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		harness.Answer(_ => new LuaJobStop(true, true, true, "stopped"));

		JobStopResult stopped = harness.Jobs.Stop(job.Id, Token);

		Assert.Equal((true, false), (stopped.Released, stopped.AlreadyReleased));
		Assert.Equal("mcp_job_stop", harness.LuaCalls.Last().Operation);
		Assert.Equal(JobState.Stopped, job.State);
		Assert.True(harness.Jobs.Stop(job.Id, Token).AlreadyReleased);
		Assert.Single(harness.LuaCalls);
		Assert.Equal(0, harness.Resources.Count);
	}

	[Fact]
	public void Dispose_LuaJob_RunsItsBoundedStopHookBeforeTheActivationEnds()
	{
		StateTestHarness harness = new();
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		harness.Answer<LuaJobStop>(source =>
		{
			Assert.Contains(job.Id, source, StringComparison.Ordinal);
			return new LuaJobStop(true, true, true, "stopped");
		});

		harness.Jobs.Dispose();

		Assert.Equal("mcp_job_stop", Assert.Single(harness.LuaCalls).Operation);
		Assert.Equal(JobState.Stopped, job.State);
		Assert.Equal((0, 0), (harness.Jobs.Count, harness.Resources.Count));
	}

	[Fact]
	public void LuaJob_StopWithFailedCleanup_IsAPartialEffectThatNeedsManualRecovery()
	{
		StateTestHarness harness = new();
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		harness.Answer(_ => new LuaJobStop(true, true, false, "stopped", "breakpoint removal refused"));

		CheatEngineToolException
			error = Assert.Throws<CheatEngineToolException>(() => harness.Jobs.Stop(job.Id, Token));

		Assert.Equal((ToolErrorKind.PartialEffect, false), (error.Error.Kind, error.Error.Retryable));
		Assert.Contains(McpStateLedger.CleanupFailedMessage, error.Error.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("breakpoint removal refused", error.Error.Message, StringComparison.Ordinal);
		Assert.True(error.Error.Details!.Value.GetProperty("release").GetProperty("requiresManualRecovery")
			.GetBoolean());
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Stop(job.Id, Token)).Kind);
		Assert.Equal(0, harness.Resources.Count);
	}

	[Fact]
	public void LuaJob_PollOfASweptJob_IsNotFoundAndDropsTheHandle()
	{
		StateTestHarness harness = new();
		LuaJob<long> job = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		harness.Declare<KernelPage>("not_found", "Unknown or expired job.");

		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => job.Poll(0, 10, Token)).Kind);

		Assert.True(job.IsEnded);
		Assert.Equal(ToolErrorKind.NotFound, Refusal(() => harness.Jobs.Get(job.Id)).Kind);
		Assert.Equal(0, harness.Resources.Count);
	}

	[Fact]
	public async Task List_LuaAndManagedJobs_UsesOneDispatchForTheLuaStatuses()
	{
		StateTestHarness harness = new();
		ManagedJob<long> managed = harness.Jobs.StartManaged<long>("probe", TimeSpan.FromSeconds(60), 8,
			static (_, _) => Task.CompletedTask);
		await managed.Completion.WaitAsync(Wait, Token);
		harness.Time.Advance(TimeSpan.FromSeconds(1));
		LuaJob<long> lua = harness.Jobs.StartLua("capture", TimeSpan.FromSeconds(60), 16,
			StateTestJsonContext.Default.Int64, static _ =>
			{
			});
		harness.Answer(_ => new LuaJobStatuses([new JobStatus(lua.Id, "capture", JobState.Completed, 3, 57, 4, 4, 0)]));
		int before = harness.Dispatches;

		IReadOnlyList<JobStatus> jobs = harness.Jobs.List(Token);

		Assert.Equal(before + 1, harness.Dispatches);
		Assert.Equal([managed.Id, lua.Id], jobs.Select(static status => status.JobId).ToArray());
		Assert.Equal((JobState.Completed, JobState.Completed), (jobs[0].State, jobs[1].State));
		Assert.Equal(lua.CreatedUtc, jobs[1].CreatedUtc);
		Assert.False(lua.HoldsHostState);
		Assert.Empty(new StateTestHarness().Jobs.List(Token));
	}

	private static Exception Failure(string failure)
	{
		return failure switch
		{
			"fault" => new InvalidOperationException(@"C:\secret\path"),
			"contract" => CheatEngineToolException.NotFound("The map is gone."),
			"target" => new CheatEngineToolException(new ToolError(ToolErrorKind.TargetChanged,
				"The process changed.", null, ToolHostEffect.Unknown, false)),
			"stopping" => new CheatEngineToolException(new ToolError(ToolErrorKind.Stopping,
				"The activation is stopping.", null, ToolHostEffect.NotStarted, false)),
			_ => new ObjectDisposedException("scope")
		};
	}

	private static ToolError Refusal(Action call)
	{
		return Assert.Throws<CheatEngineToolException>(call).Error;
	}

	private static ToolError Refusal<T>(Func<T> call)
	{
		return Assert.Throws<CheatEngineToolException>(() => call()).Error;
	}

	private static JsonElement Json(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}

	private sealed class PollClock : TimeProvider
	{
		internal Action? OnRead
		{
			get;
			set;
		}

		public override DateTimeOffset GetUtcNow()
		{
			OnRead?.Invoke();
			return DateTimeOffset.UnixEpoch;
		}
	}
}
