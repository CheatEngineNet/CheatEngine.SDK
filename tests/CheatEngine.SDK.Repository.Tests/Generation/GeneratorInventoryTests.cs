using System.Text.RegularExpressions;

using CheatEngine.SDK.Repository.Tests.Infrastructure;

namespace CheatEngine.SDK.Repository.Tests.Generation;

/// <summary>
///     Repository guards for the Roslyn components (audit A19-18, A19-20, A00-21, ADR-05): the source generator
///     inventory is the reviewed set, every analyzer and generator keeps the extended analyzer rules (RS1035: no file,
///     environment, console or culture access inside the compiler), and no generator embeds a path to a local Cheat
///     Engine installation or reads its <c>celua.txt</c>.
/// </summary>
public sealed partial class GeneratorInventoryTests
{
	// ADR-05: adding a generator (or a shared component) is a review decision, recorded here.
	private static readonly string[] s_reviewedSourceGeneratorProjects =
	[
		"src/CheatEngine.SDK.SourceGenerators.EngineApi/CheatEngine.SDK.SourceGenerators.EngineApi.csproj",
		"src/CheatEngine.SDK.SourceGenerators.EntryPoint/CheatEngine.SDK.SourceGenerators.EntryPoint.csproj",
		"src/CheatEngine.SDK.SourceGenerators.LuaBindings/CheatEngine.SDK.SourceGenerators.LuaBindings.csproj",
		"src/CheatEngine.SDK.SourceGenerators.LuaBridgeContract/CheatEngine.SDK.SourceGenerators.LuaBridgeContract.csproj",
		"src/CheatEngine.SDK.SourceGenerators.Shared/CheatEngine.SDK.SourceGenerators.Shared.csproj"
	];

	// The shared project holds emitters and models only: it declares no [Generator] of its own.
	private static readonly string[] s_generatorDeclaringProjects =
	[
		"src/CheatEngine.SDK.SourceGenerators.EngineApi",
		"src/CheatEngine.SDK.SourceGenerators.EntryPoint",
		"src/CheatEngine.SDK.SourceGenerators.LuaBindings",
		"src/CheatEngine.SDK.SourceGenerators.LuaBridgeContract"
	];

	[Fact]
	public void Product_projects_are_direct_children_of_src()
	{
		string[] projects =
		[
			.. RepositoryRoot.EnumerateSourceFiles("*.csproj")
				.Where(static path => path.StartsWith("src/", StringComparison.Ordinal))
		];
		Assert.NotEmpty(projects);
		Assert.All(projects, static path => Assert.Equal(3, path.Split('/').Length));
		Assert.All(RepositoryRoot.EnumerateSourceFiles("*.csproj"), static path =>
			Assert.True(path.StartsWith("src/", StringComparison.Ordinal) ||
				path.StartsWith("tests/", StringComparison.Ordinal), $"Unexpected project outside src/ or tests/: {path}"));
	}

	[Fact]
	public void Source_generator_projects_are_exactly_the_reviewed_set()
	{
		string[] projects =
		[
			.. RepositoryRoot.EnumerateSourceFiles("*.csproj")
				.Where(static path => path.StartsWith("src/CheatEngine.SDK.SourceGenerators.", StringComparison.Ordinal))
				.Order(StringComparer.Ordinal)
		];

		Assert.Equal(s_reviewedSourceGeneratorProjects, projects);

		string[] declaring =
		[
			.. ComponentSources()
				.Where(static path => GeneratorAttribute().IsMatch(Read(path)))
				.Select(static path => string.Join('/', path.Split('/').Take(2)))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal)
		];
		Assert.Equal(s_generatorDeclaringProjects, declaring);
	}

	[Fact]
	public void Every_roslyn_component_keeps_the_extended_analyzer_rules()
	{
		string props = Read("eng/RoslynComponent.props");
		Assert.Contains("<EnforceExtendedAnalyzerRules>true</EnforceExtendedAnalyzerRules>", props,
			StringComparison.Ordinal);
		Assert.Contains("<IsRoslynComponent>true</IsRoslynComponent>", props, StringComparison.Ordinal);

		// The profile is imported by folder: every analyzer and generator project under src/ gets it.
		XDocument build = XDocument.Parse(Read("Directory.Build.props"));
		XElement profile = Assert.Single(build.Descendants("_CheatEngineSdkCompilerProject"));
		Assert.Equal("true", profile.Value);
		const string analyzer = "$(_CheatEngineSdkFolder.StartsWith('src/CheatEngine.SDK.Analyzers'))";
		const string generator = "$(_CheatEngineSdkFolder.StartsWith('src/CheatEngine.SDK.SourceGenerators.'))";
		string condition = profile.Attribute("Condition")!.Value;
		Assert.Equal($"{analyzer} or {generator}", condition, ignoreWhiteSpaceDifferences: true);
		XElement import = Assert.Single(build.Descendants("Import"),
			static item => string.Equals((string?) item.Attribute("Project"), "$(RepoRoot)eng/RoslynComponent.props", StringComparison.Ordinal));
		Assert.Equal("'$(_CheatEngineSdkCompilerProject)' == 'true'", (string?) import.Attribute("Condition"));

		string[] components = [.. RoslynComponentProjects()];
		Assert.True(components.Length >= 7, "The Roslyn component scan found only " + components.Length + " projects.");
		foreach (string project in components)
		{
			string text = Read(project);
			Assert.DoesNotContain("EnforceExtendedAnalyzerRules", text, StringComparison.Ordinal);
			Assert.DoesNotContain("IsRoslynComponent", text, StringComparison.Ordinal);
			Assert.DoesNotContain("RS1035", text, StringComparison.Ordinal);
			Assert.DoesNotContain("RoslynComponent.props", text, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void Generators_never_embed_a_local_cheat_engine_path()
	{
		List<string> offences = [];
		foreach (string path in ComponentSources())
		{
			string text = Read(path);
			if (text.Contains("Program Files", StringComparison.OrdinalIgnoreCase) ||
				text.Contains("celua.txt", StringComparison.OrdinalIgnoreCase) ||
				DriveRootedPath().IsMatch(text))
			{
				offences.Add(path);
			}
		}

		Assert.True(offences.Count == 0,
			"Generators and analyzers must take Cheat Engine facts from committed specs, never from a local installation: " +
			string.Join(", ", offences));
	}

	private static IEnumerable<string> RoslynComponentProjects()
	{
		return RepositoryRoot.EnumerateSourceFiles("*.csproj").Where(static path =>
			path.StartsWith("src/CheatEngine.SDK.Analyzers", StringComparison.Ordinal) ||
			path.StartsWith("src/CheatEngine.SDK.SourceGenerators.", StringComparison.Ordinal));
	}

	private static IEnumerable<string> ComponentSources()
	{
		return RepositoryRoot.EnumerateSourceFiles("*.cs").Where(static path =>
			path.StartsWith("src/CheatEngine.SDK.Analyzers", StringComparison.Ordinal) ||
			path.StartsWith("src/CheatEngine.SDK.SourceGenerators.", StringComparison.Ordinal));
	}

	private static string Read(string relativePath)
	{
		return File.ReadAllText(Path.Combine(RepositoryRoot.Path, relativePath));
	}

	[GeneratedRegex(@"^\s*\[Generator[(\]]", RegexOptions.Multiline, 1000)]
	private static partial Regex GeneratorAttribute();

	// A drive-rooted Windows path in code or text ("C:\..." or "D:/..."), not a URI scheme such as "https://".
	[GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z]:[\\/](?![\\/])", RegexOptions.None, 1000)]
	private static partial Regex DriveRootedPath();
}
