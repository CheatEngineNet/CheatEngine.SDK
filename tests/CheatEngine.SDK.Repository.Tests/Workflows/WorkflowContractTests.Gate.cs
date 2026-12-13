using System.Globalization;

using YamlDotNet.RepresentationModel;

namespace CheatEngine.SDK.Repository.Tests.Workflows;

/// <summary>
///     The required check "CI / Gate" (contract 1.2 and 1.7): the callers, the gate job and its inputs, the job table of
///     ci.yml, the Sonda expectation and the triggers.
/// </summary>
public sealed partial class WorkflowContractTests
{
	private const string PipelineUses = "./.github/workflows/ci.yml";

	[Fact]
	public void Callers_invoke_ci_through_job_ci_named_CI()
	{
		foreach (string caller in WorkflowContract.Callers)
		{
			WorkflowJob job = WorkflowFile.LoadWorkflow(caller).Job(WorkflowContract.CallerJobId);
			Assert.True(string.Equals(WorkflowContract.CallerJobName, job.Name, StringComparison.Ordinal),
				$"{job.Location} must be named '{WorkflowContract.CallerJobName}': the required check is 'CI / Gate'.");
			Assert.Equal(PipelineUses, job.Uses);
		}

		// No other job calls the pipeline: a second caller would publish the gate under another check name.
		foreach (WorkflowFile workflow in WorkflowFile.LoadWorkflows())
		{
			foreach (WorkflowJob job in workflow.Jobs())
			{
				if (string.Equals(job.Uses, PipelineUses, StringComparison.Ordinal))
				{
					Assert.True(string.Equals(job.Id, WorkflowContract.CallerJobId, StringComparison.Ordinal) &&
								string.Equals(job.Name, WorkflowContract.CallerJobName, StringComparison.Ordinal),
						$"{job.Location} calls ci.yml; only a job 'ci' named 'CI' may.");
				}
			}
		}
	}

	[Fact]
	public void Pull_request_and_main_callers_request_sonda_and_the_release_run_never_does()
	{
		foreach (string caller in new[] { "pull-request-ci.yml", "main-ci.yml" })
		{
			WorkflowJob job = WorkflowFile.LoadWorkflow(caller).Job(WorkflowContract.CallerJobId);
			Assert.Equal("true", WorkflowJob.With(job.Node, "sonda"));
			Assert.False(WorkflowFile.Has(job.Node, "secrets"));
		}

		// The tag run builds the release candidate; SONDA_EXPECTED is false there (contract 1.11).
		WorkflowJob release = WorkflowFile.LoadWorkflow("release.yml").Job(WorkflowContract.CallerJobId);
		Assert.Null(WorkflowJob.With(release.Node, "sonda"));
	}

	[Fact]
	public void Gate_job_is_named_Gate_runs_always_and_has_no_permissions()
	{
		WorkflowJob gate = Pipeline().Job(WorkflowContract.GateJobId);

		Assert.Equal(WorkflowContract.GateJobName, gate.Name);
		Assert.Equal("always()", gate.Condition);
		Assert.True(gate.Node.Children.TryGetValue(new YamlScalarNode("permissions"), out YamlNode? permissions),
			"The gate must declare 'permissions: {}'.");
		Assert.Empty(Assert.IsType<YamlMappingNode>(permissions).Children);
		Assert.Empty(gate.StepsUsing("actions/checkout@"));

		YamlMappingNode step = Assert.Single(gate.Steps);
		Assert.Equal("${{ toJSON(needs) }}", WorkflowJob.Env(step, "NEEDS"));
		string run = WorkflowFile.Scalar(step, "run") ?? "";
		// Data-driven: the verdict comes from a required result per job, never from chained -and/-or conditions.
		Assert.DoesNotContain(" -and ", run, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(" -or ", run, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("$required = 'success'", run, StringComparison.Ordinal);
		Assert.Contains("$required = 'skipped'", run, StringComparison.Ordinal);
		Assert.Contains("if ($result -ne $required)", run, StringComparison.Ordinal);
		Assert.Contains("| Job | Result | Required | Reason |", run, StringComparison.Ordinal);
		Assert.Contains("Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8", run,
			StringComparison.Ordinal);
		Assert.Contains("exit 1", run, StringComparison.Ordinal);
	}

	[Fact]
	public void Gate_needs_every_other_ci_job_except_the_advisory_allowlist()
	{
		WorkflowFile pipeline = Pipeline();
		HashSet<string> needs = new(pipeline.Job(WorkflowContract.GateJobId).Needs(), StringComparer.Ordinal);
		HashSet<string> expected = new(StringComparer.Ordinal);
		foreach (WorkflowJob job in pipeline.Jobs())
		{
			if (string.Equals(job.Id, WorkflowContract.GateJobId, StringComparison.Ordinal))
			{
				continue;
			}

			if (WorkflowContract.AdvisoryJobs.Contains(job.Id))
			{
				Assert.Equal("true", WorkflowFile.Scalar(job.Node, "continue-on-error"));
				Assert.False(needs.Contains(job.Id), $"The advisory job '{job.Id}' must stay out of gate.needs.");
				continue;
			}

			expected.Add(job.Id);
		}

		List<string> missing = [.. expected.Except(needs, StringComparer.Ordinal)];
		List<string> extra = [.. needs.Except(expected, StringComparer.Ordinal)];
		Assert.True(missing.Count == 0 && extra.Count == 0,
			$"gate.needs must list every other ci.yml job. Missing: {string.Join(", ", missing)}. Unknown: {string.Join(", ", extra)}.");
	}

	[Fact]
	public void Ci_jobs_match_the_frozen_contract_ids_and_names()
	{
		Dictionary<string, WorkflowJob> jobs = new(StringComparer.Ordinal);
		foreach (WorkflowJob job in Pipeline().Jobs())
		{
			jobs.Add(job.Id, job);
		}

		foreach (PipelineJob expected in WorkflowContract.Jobs)
		{
			Assert.True(jobs.Remove(expected.Id, out WorkflowJob? job), $"ci.yml has no job '{expected.Id}'.");
			Assert.Equal(expected.Name, job.Name);
			Assert.Equal(expected.RunsOn, job.RunsOn);
			Assert.Equal(expected.TimeoutMinutes?.ToString(CultureInfo.InvariantCulture),
				WorkflowFile.Scalar(job.Node, "timeout-minutes"));
		}

		// Anything else must be a job id reserved for a later wave, with its reserved name.
		foreach (WorkflowJob job in jobs.Values)
		{
			Assert.True(WorkflowContract.ReservedJobs.TryGetValue(job.Id, out string? name),
				$"ci.yml job '{job.Id}' is not in the contract (shared contract 1.6).");
			Assert.Equal(name, job.Name);
		}
	}

	[Fact]
	public void Ci_declares_exactly_the_contract_inputs()
	{
		YamlMappingNode call = Assert.IsType<YamlMappingNode>(Pipeline().Trigger("workflow_call"));
		Assert.Equal(["workflow_call"], Pipeline().Triggers());

		YamlMappingNode inputs = Assert.IsType<YamlMappingNode>(WorkflowFile.Mapping(call, "inputs"));
		Assert.Equal(["sonda", "package-version", "package-retention-days"], WorkflowFile.Keys(inputs));
		AssertInput(inputs, "sonda", "boolean", "false");
		AssertInput(inputs, "package-version", "string", "");
		AssertInput(inputs, "package-retention-days", "number", "7");

		Assert.False(WorkflowFile.Has(call, "secrets"));
		Assert.False(WorkflowFile.Has(call, "outputs"), "ci.yml has no workflow_call outputs in v1 (contract 1.4).");

		// No repository variable steers the pipeline (contract 1.4).
		Assert.DoesNotContain("vars.", Pipeline().Text, StringComparison.Ordinal);
	}

	[Fact]
	public void Sonda_condition_equals_the_gate_sonda_expected_expression()
	{
		WorkflowFile pipeline = Pipeline();
		string condition = WorkflowFile.NormalizeWhitespace(pipeline.Job("sonda").Condition ?? "");
		YamlMappingNode gateStep = Assert.Single(pipeline.Job(WorkflowContract.GateJobId).Steps);
		string expected = WorkflowFile.NormalizeWhitespace(WorkflowJob.Env(gateStep, "SONDA_EXPECTED") ?? "");

		Assert.Equal(WorkflowContract.SondaExpected, condition);
		Assert.Equal(condition, expected);
	}

	[Fact]
	public void Sonda_consumes_coverage_and_enforces_the_quality_gate_without_secrets()
	{
		WorkflowJob sonda = Pipeline().Job("sonda");
		Assert.Equal("./.github/workflows/sonda.yml", sonda.Uses);
		Assert.Equal(["build-test"], sonda.Needs());
		Assert.False(WorkflowFile.Has(sonda.Node, "secrets"));

		WorkflowFile workflow = WorkflowFile.LoadWorkflow(WorkflowContract.Sonda);
		Assert.False(WorkflowFile.Has(Assert.IsType<YamlMappingNode>(workflow.Trigger("workflow_call")), "secrets"));
		WorkflowJob analyze = workflow.Job("analyze");
		YamlMappingNode checkout = analyze.Step("Checkout");
		Assert.Equal("0", WorkflowJob.With(checkout, "fetch-depth"));
		Assert.Equal("false", WorkflowJob.With(checkout, "persist-credentials"));
		Assert.Equal("coverage", WorkflowJob.With(analyze.Step("Download coverage"), "name"));

		string install = WorkflowFile.Scalar(analyze.Step("Install verified Sonda"), "run") ?? "";
		Assert.Contains("sha256sum --check", install, StringComparison.Ordinal);
		Assert.Contains("gh attestation verify", install, StringComparison.Ordinal);
		string prepare = WorkflowFile.Scalar(analyze.Step("Prepare the comparison"), "run") ?? "";
		Assert.Contains("git show", prepare, StringComparison.Ordinal);
		Assert.Contains("git worktree add", prepare, StringComparison.Ordinal);
		Assert.Contains("git merge-base HEAD", prepare, StringComparison.Ordinal);
		Assert.Contains("git diff --exit-code --name-only --find-renames=100% --diff-filter=r", prepare, StringComparison.Ordinal);
		Assert.Contains("git diff --quiet HEAD \"$scan_commit\"", prepare, StringComparison.Ordinal);
		string scan = WorkflowFile.Scalar(analyze.Step("Scan and enforce the quality gate"), "run") ?? "";
		Assert.Contains("--sandbox require", scan, StringComparison.Ordinal);
		Assert.Contains("--new-code", scan, StringComparison.Ordinal);
		Assert.Contains("--coverage", scan, StringComparison.Ordinal);
		Assert.DoesNotContain("--no-gate", scan, StringComparison.Ordinal);
		Assert.Equal("sonda-report", WorkflowJob.With(analyze.Step("Upload Sonda report"), "name"));
	}

	[Fact]
	public void No_workflow_uses_pull_request_target_or_a_merge_group_trigger()
	{
		foreach (WorkflowFile workflow in WorkflowFile.LoadWorkflows())
		{
			IReadOnlyList<string> triggers = workflow.Triggers();
			Assert.False(triggers.Contains("pull_request_target", StringComparer.Ordinal),
				$"{workflow.FileName} must not use pull_request_target: it runs pull-request code with the base repository's secrets.");
			Assert.False(triggers.Contains("merge_group", StringComparer.Ordinal),
				$"{workflow.FileName} must not listen to merge_group: there is no merge queue, and an untested event path must not feed the required check.");
		}
	}

	[Fact]
	public void Pull_request_and_policy_workflows_have_no_path_filters()
	{
		foreach (string fileName in new[] { "pull-request-ci.yml", "pr-policy.yml" })
		{
			WorkflowFile? workflow = WorkflowFile.TryLoadWorkflow(fileName);
			if (workflow is null)
			{
				// pr-policy.yml no longer exists (the PR title/changelog policy engine was removed); pull-request-ci.yml
				// must always exist.
				Assert.False(string.Equals(fileName, "pull-request-ci.yml", StringComparison.Ordinal),
					$"{fileName} is missing.");
				continue;
			}

			foreach (string trigger in workflow.Triggers())
			{
				YamlMappingNode? configuration = workflow.Trigger(trigger);
				if (configuration is null)
				{
					continue;
				}

				Assert.False(
					WorkflowFile.Has(configuration, "paths") || WorkflowFile.Has(configuration, "paths-ignore"),
					$"{fileName} '{trigger}' must not filter paths: its required check must report on every pull request.");
			}
		}
	}

	[Fact]
	public void Main_ci_runs_every_push_to_main_without_a_concurrency_group()
	{
		WorkflowFile main = WorkflowFile.LoadWorkflow("main-ci.yml");

		Assert.Equal(["push", "workflow_dispatch"], main.Triggers());
		YamlMappingNode push = Assert.IsType<YamlMappingNode>(main.Trigger("push"));
		Assert.Equal(["main"],
			WorkflowFile.ScalarValues(Assert.IsType<YamlSequenceNode>(WorkflowFile.Sequence(push, "branches"))));
		Assert.False(WorkflowFile.Has(main.Root, "concurrency"),
			"main-ci.yml keeps every main commit's run: a concurrency group would cancel or drop intermediate runs.");
	}

	[Fact]
	public void Pull_request_ci_skips_drafts_and_cancels_superseded_runs()
	{
		WorkflowFile pullRequest = WorkflowFile.LoadWorkflow("pull-request-ci.yml");

		Assert.Equal(["pull_request"], pullRequest.Triggers());
		YamlMappingNode trigger = Assert.IsType<YamlMappingNode>(pullRequest.Trigger("pull_request"));
		Assert.Equal(["opened", "synchronize", "reopened", "ready_for_review"],
			WorkflowFile.ScalarValues(Assert.IsType<YamlSequenceNode>(WorkflowFile.Sequence(trigger, "types"))));
		Assert.Equal("${{ !github.event.pull_request.draft }}",
			pullRequest.Job(WorkflowContract.CallerJobId).Condition);

		YamlMappingNode concurrency =
			Assert.IsType<YamlMappingNode>(WorkflowFile.Mapping(pullRequest.Root, "concurrency"));
		Assert.Equal("${{ github.workflow }}-${{ github.event.pull_request.number }}",
			WorkflowFile.Scalar(concurrency, "group"));
		Assert.Equal("true", WorkflowFile.Scalar(concurrency, "cancel-in-progress"));
	}

	private static void AssertInput(YamlMappingNode inputs, string name, string type, string defaultValue)
	{
		YamlMappingNode input = Assert.IsType<YamlMappingNode>(WorkflowFile.Mapping(inputs, name));
		Assert.Equal(type, WorkflowFile.Scalar(input, "type"));
		Assert.Equal(defaultValue, WorkflowFile.Scalar(input, "default"));
	}
}
