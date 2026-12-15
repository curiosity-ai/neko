using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using Neko.Builder;

namespace Neko.Tests
{
    // Neko compiles live samples with the Transpose release that built the Tesserae
    // package, read from the build stamp Transpose embeds in every assembly. These pin
    // the stamp format Neko reads (`Transpose.Build.json`, as Transpose's own
    // BuildStamp writes it), so a change there shows up here rather than as a site
    // that cannot find its compiler.
    public class TransposeToolTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "neko-tps-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { /* best effort */ }
        }

        private string WriteAssembly(string name, string stampJson)
        {
            var compilation = CSharpCompilation.Create(
                name,
                new[] { CSharpSyntaxTree.ParseText("public class Stamped { }") },
                references: new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var resources = stampJson == null
                ? Array.Empty<ResourceDescription>()
                : new[]
                {
                    new ResourceDescription(TransposeTool.StampResourceName,
                        () => new MemoryStream(new UTF8Encoding(false).GetBytes(stampJson)), isPublic: false),
                };

            var path = Path.Combine(_dir, name + ".dll");
            using (var stream = File.Create(path))
            {
                var emit = compilation.Emit(stream, manifestResources: resources);
                Assert.That(emit.Success, Is.True, string.Join("; ", emit.Diagnostics.Select(d => d.ToString())));
            }
            return path;
        }

        [Test]
        public void ReadsTheCompilerVersionFromTheStamp()
        {
            var path = WriteAssembly("tss", JsonSerializer.Serialize(new
            {
                compilerVersion = "26.12.9163",
                minimumCompilerVersion = "26.12.9000",
            }, new JsonSerializerOptions { WriteIndented = true }));

            Assert.That(TransposeTool.ReadCompilerVersion(path), Is.EqualTo("26.12.9163"));
        }

        [Test]
        public void FallsBackToTheMinimumWhenOnlyItIsStamped()
        {
            var path = WriteAssembly("tss", "{ \"minimumCompilerVersion\": \"26.11.8134\" }");

            Assert.That(TransposeTool.ReadCompilerVersion(path), Is.EqualTo("26.11.8134"));
        }

        [Test]
        public void AnUnstampedAssemblyHasNoVersion()
        {
            Assert.That(TransposeTool.ReadCompilerVersion(WriteAssembly("plain", null)), Is.Null);
        }

        [Test]
        public void AFileThatIsNotAnAssemblyHasNoVersion()
        {
            var path = Path.Combine(_dir, "not-an-assembly.dll");
            File.WriteAllText(path, "not a PE file");

            Assert.That(TransposeTool.ReadCompilerVersion(path), Is.Null);
        }

        [Test]
        public void ThePackageRidIsOneTransposePublishes()
        {
            var published = new[]
            {
                "win-x64", "win-arm64", "win-x86",
                "linux-x64", "linux-arm64", "linux-musl-x64", "linux-musl-arm64",
                "osx-x64", "osx-arm64",
            };

            Assert.That(published, Does.Contain(TransposeTool.PackageRid()));
        }

        [Test]
        public void ErrorsKeepOnlyErrorLinesWithoutTheScratchPath()
        {
            var project = Path.Combine(_dir, "work");
            var output = "tps: compiling App.csproj" + Environment.NewLine
                         + Path.Combine(project, "App.cs") + "(3,5): error CS0103: The name 'Foo' does not exist" + Environment.NewLine
                         + "Build FAILED." + Environment.NewLine;

            Assert.That(TransposeTool.Errors(output, project),
                Is.EqualTo("App.cs(3,5): error CS0103: The name 'Foo' does not exist"));
        }

        [Test]
        public void ErrorsShowTheWholeOutputWhenNoLineIsAnError()
        {
            Assert.That(TransposeTool.Errors("  something went wrong  ", null), Is.EqualTo("something went wrong"));
        }

        [Test]
        public void TheRestoredTesseraePackageNamesItsCompiler()
        {
            // Every Tesserae built by Transpose carries the stamp; a release without one
            // would leave Neko unable to pick a compiler. Uses whatever Tesserae is in
            // the local NuGet cache, so it runs offline.
            var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages", "tesserae");
            var tss = Directory.Exists(packages)
                ? Directory.GetDirectories(packages)
                    .Where(d => Path.GetFileName(d).StartsWith("2026.1", StringComparison.Ordinal))
                    .OrderByDescending(d => d, StringComparer.Ordinal)
                    .SelectMany(d => Directory.Exists(Path.Combine(d, "lib")) ? Directory.GetFiles(Path.Combine(d, "lib"), "tss.dll", SearchOption.AllDirectories) : Array.Empty<string>())
                    .FirstOrDefault()
                : null;

            if (tss == null) Assert.Ignore("No Transpose-built Tesserae in the local NuGet cache.");

            Assert.That(NuGet.Versioning.NuGetVersion.TryParse(TransposeTool.ReadCompilerVersion(tss), out _), Is.True,
                $"{tss} carries no readable Transpose build stamp");
        }
    }
}
