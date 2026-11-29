using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using MiHomeLib.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace MiHomeUnitTests.Generators;

public sealed class ProtocolDeviceCatalogGeneratorTests
{
    [Fact]
    public void Generates_Protocol_Factories_And_Merges_Partial_Device_Attributes()
    {
        var result = RunGenerator("""
            using System;

            namespace MiHomeLib.Protocols
            {
                internal enum DeviceProtocol { XiaomiGateway2, LumiMqtt, LumiBle, LumiMesh }

                [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
                internal sealed class ProtocolDeviceModelAttribute : Attribute
                {
                    public ProtocolDeviceModelAttribute(DeviceProtocol protocol, string model, int pdid = 0) { }
                }

                internal sealed record ProtocolDeviceEntry(
                    Type DeviceType,
                    Func<string, int, object, object>? ByModel,
                    Func<string, object, object>? ByPdid);
            }

            namespace Sample
            {
                using MiHomeLib.Protocols;

                [ProtocolDeviceModel(DeviceProtocol.LumiMesh, "mesh.device", 1946)]
                public partial class DualDevice
                {
                    public DualDevice(string id, int shortId, object loggerFactory) { }
                    public DualDevice(string id, object loggerFactory) { }
                }

                [ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, "gateway.device")]
                public partial class DualDevice { }

                [ProtocolDeviceModel(DeviceProtocol.LumiMqtt, "mqtt.device")]
                public class ModelDevice
                {
                    public ModelDevice(string id, int shortId, object loggerFactory) { }
                }

                [ProtocolDeviceModel(DeviceProtocol.LumiBle, "ble.device", 1945)]
                public class PdidDevice
                {
                    public PdidDevice(string id, object loggerFactory) { }
                }
            }
            """);

        result.Generator.Diagnostics.Should().BeEmpty();
        result.CompilationDiagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty();

        var generated = result.Generator.GeneratedSources.Single().SourceText.ToString();
        generated.Split("new(typeof(global::Sample.DualDevice)", StringSplitOptions.None).Length.Should().Be(2);
        generated.Should().Contain(
            "new(typeof(global::Sample.DualDevice), static (id, shortId, loggerFactory) => new global::Sample.DualDevice(id, shortId, loggerFactory), static (id, loggerFactory) => new global::Sample.DualDevice(id, loggerFactory)),");
        generated.Should().Contain(
            "new(typeof(global::Sample.ModelDevice), static (id, shortId, loggerFactory) => new global::Sample.ModelDevice(id, shortId, loggerFactory), null),");
        generated.Should().Contain(
            "new(typeof(global::Sample.PdidDevice), null, static (id, loggerFactory) => new global::Sample.PdidDevice(id, loggerFactory)),");
        generated.IndexOf("DualDevice", StringComparison.Ordinal).Should()
            .BeLessThan(generated.IndexOf("ModelDevice", StringComparison.Ordinal));
        generated.IndexOf("ModelDevice", StringComparison.Ordinal).Should()
            .BeLessThan(generated.IndexOf("PdidDevice", StringComparison.Ordinal));
    }

    private static (GeneratorRunResult Generator, System.Collections.Immutable.ImmutableArray<Diagnostic> CompilationDiagnostics)
        RunGenerator(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "ProtocolDeviceCatalogGeneratorTests",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ProtocolDeviceCatalogGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);
        return (driver.GetRunResult().Results.Single(), outputCompilation.GetDiagnostics());
    }
}
