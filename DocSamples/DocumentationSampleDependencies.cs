using Microsoft.Extensions.Logging;

namespace DocSamples;

/// <summary>
/// Pins the dependency set used by the documentation examples. The Roslyn test
/// <c>MiHomeUnitTests/Protocols/DocumentationSamplesTests.cs</c> compiles every C# block from the
/// documentation with the assemblies of this project, so the examples are checked against the same
/// packages the project itself builds with.
/// </summary>
internal static class DocumentationSampleDependencies
{
    /// <summary>The logging setup shown in the README.</summary>
    internal static ILoggerFactory CreateDocumentationLoggerFactory() =>
        LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
}
