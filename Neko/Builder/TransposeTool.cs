using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NuGet.Versioning;

namespace Neko.Builder
{
    /// <summary>
    /// The Transpose compiler (<c>tps</c>) that live <c>tesserae</c> samples are compiled with.
    /// </summary>
    /// <remarks>
    /// Neko does not ship a compiler. Every Transpose assembly carries a build stamp naming the
    /// compiler that built it, and a compiler refuses an assembly built by a newer one (TPS0008).
    /// A compiler built into Neko therefore broke every sample the day Tesserae was released with
    /// a newer Transpose. Instead, Neko reads the stamp of the Tesserae package it compiles
    /// against and runs that exact <c>Transpose.Compiler</c> release, downloaded from NuGet once
    /// and kept per user. It runs as its own process, so its Roslyn never meets Neko's.
    /// </remarks>
    internal static class TransposeTool
    {
        /// <summary>The manifest resource Transpose writes its build stamp to.</summary>
        internal const string StampResourceName = "Transpose.Build.json";

        private const string ToolPackageId = "Transpose.Compiler";
        private const string NuGetFlatContainer = "https://api.nuget.org/v3-flatcontainer/";

        private static readonly HttpClient _httpClient = new HttpClient();
        private static readonly SemaphoreSlim _installLock = new SemaphoreSlim(1, 1);
        private static readonly ConcurrentDictionary<string, string> _installed = new ConcurrentDictionary<string, string>();
        private static readonly ConcurrentDictionary<string, NuGetVersion> _versionByTesserae = new ConcurrentDictionary<string, NuGetVersion>();

        /// <summary>
        /// The compiler version recorded in a Transpose assembly's build stamp, or null when the
        /// assembly carries none or cannot be read. Reads the manifest resource table only, the
        /// way Transpose's own <c>BuildStamp.TryRead</c> does: a Tesserae DLL is tens of MB of
        /// embedded JavaScript, and none of that is needed here.
        /// </summary>
        internal static string ReadCompilerVersion(string assemblyPath)
        {
            try
            {
                using var file = File.OpenRead(assemblyPath);
                using var pe = new PEReader(file);
                if (!pe.HasMetadata) return null;

                var metadata = pe.GetMetadataReader();
                foreach (var handle in metadata.ManifestResources)
                {
                    var resource = metadata.GetManifestResource(handle);
                    if (!resource.Implementation.IsNil) continue;
                    if (!string.Equals(metadata.GetString(resource.Name), StampResourceName, StringComparison.OrdinalIgnoreCase)) continue;

                    var corHeader = pe.PEHeaders.CorHeader;
                    if (corHeader == null || corHeader.ResourcesDirectory.Size == 0) return null;

                    // Each embedded resource sits at its own offset in the resources
                    // directory, prefixed with its length as a 4-byte little-endian int.
                    var block = pe.GetSectionData(corHeader.ResourcesDirectory.RelativeVirtualAddress);
                    var start = (int)resource.Offset;
                    if (start < 0 || start + sizeof(int) > block.Length) return null;
                    var reader = block.GetReader(start, block.Length - start);
                    var size = reader.ReadInt32();
                    if (size < 0 || size > reader.RemainingBytes) return null;

                    using var doc = JsonDocument.Parse(reader.ReadBytes(size));
                    if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

                    // The version that built the package is the one to use. The minimum is
                    // the same value today; it is the fallback should the two ever differ
                    // in a stamp that only carries one.
                    return ReadString(doc.RootElement, "compilerVersion")
                           ?? ReadString(doc.RootElement, "minimumCompilerVersion");
                }
            }
            catch
            {
                // Not a stamp we can read: the caller reports the package as unstamped.
            }
            return null;
        }

        private static string ReadString(JsonElement obj, string name)
        {
            foreach (var property in obj.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(property.Value.GetString()))
                {
                    return property.Value.GetString();
                }
            }
            return null;
        }

        /// <summary>
        /// The Transpose version the restored Tesserae <paramref name="tesseraeVersion"/> was built
        /// with, read from the stamp of its <c>tss.dll</c>.
        /// </summary>
        internal static NuGetVersion ResolveVersion(NuGetVersion tesseraeVersion)
        {
            return _versionByTesserae.GetOrAdd(tesseraeVersion.ToString(), _ =>
            {
                var packageDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".nuget", "packages", "tesserae", tesseraeVersion.ToString(), "lib");

                var tss = Directory.Exists(packageDir)
                    ? Directory.GetFiles(packageDir, "tss.dll", SearchOption.AllDirectories).FirstOrDefault()
                    : null;

                if (tss == null)
                {
                    throw new TesseraeToolchainException(
                        $"Tesserae {tesseraeVersion} has no tss.dll under '{packageDir}', so the Transpose version it needs is unknown.");
                }

                var stamped = ReadCompilerVersion(tss);
                if (stamped == null || !NuGetVersion.TryParse(stamped, out var version))
                {
                    throw new TesseraeToolchainException(
                        $"Tesserae {tesseraeVersion} does not say which Transpose compiler built it (no '{StampResourceName}' stamp in tss.dll). "
                        + "Raise or remove the `tesserae.version` pin in neko.yml.");
                }

                return version;
            });
        }

        /// <summary>
        /// The runtime identifier of the <c>Transpose.Compiler.&lt;rid&gt;</c> package for this machine.
        /// Built from the OS and architecture rather than <see cref="RuntimeInformation.RuntimeIdentifier"/>,
        /// which is distro-specific (<c>ubuntu.24.04-x64</c>) for a distro-built .NET.
        /// </summary>
        internal static string PackageRid()
        {
            var arch = RuntimeInformation.OSArchitecture switch
            {
                Architecture.X64 => "x64",
                Architecture.Arm64 => "arm64",
                Architecture.X86 => "x86",
                var other => throw new TesseraeToolchainException($"The Transpose compiler is not published for the {other} architecture."),
            };

            if (OperatingSystem.IsWindows()) return "win-" + arch;
            if (OperatingSystem.IsMacOS()) return "osx-" + arch;
            if (OperatingSystem.IsLinux())
            {
                var musl = RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.OrdinalIgnoreCase)
                           || File.Exists("/etc/alpine-release");
                return (musl ? "linux-musl-" : "linux-") + arch;
            }

            throw new TesseraeToolchainException($"The Transpose compiler is not published for {RuntimeInformation.OSDescription}.");
        }

        // Per user, not per site: the tool is ~100 MB unpacked and the same for every site.
        private static string ToolsRoot() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                         "neko", "transpose");

        /// <summary>
        /// Path to <c>tps.dll</c> of Transpose <paramref name="version"/>, downloading and unpacking
        /// the tool package on first use.
        /// </summary>
        internal static async Task<string> EnsureInstalledAsync(NuGetVersion version)
        {
            var rid = PackageRid();
            var key = version + "/" + rid;
            if (_installed.TryGetValue(key, out var known)) return known;

            await _installLock.WaitAsync();
            try
            {
                if (_installed.TryGetValue(key, out known)) return known;

                var target = Path.Combine(ToolsRoot(), version.ToString(), rid);
                var tps = Path.Combine(target, "tps.dll");

                if (!File.Exists(tps))
                {
                    await DownloadAsync(version, rid, target);
                }

                if (!File.Exists(tps))
                {
                    throw new TesseraeToolchainException($"Transpose.Compiler {version} for {rid} has no tps.dll.");
                }

                _installed[key] = tps;
                return tps;
            }
            finally
            {
                _installLock.Release();
            }
        }

        private static async Task DownloadAsync(NuGetVersion version, string rid, string target)
        {
            var id = (ToolPackageId + "." + rid).ToLowerInvariant();
            var v = version.ToNormalizedString().ToLowerInvariant();
            var url = $"{NuGetFlatContainer}{id}/{v}/{id}.{v}.nupkg";

            Console.WriteLine($"Downloading the Transpose {version} compiler ({rid}) that Tesserae needs...");
            var sw = Stopwatch.StartNew();

            // Unpack next to the target and move it into place at the end, so an interrupted
            // download never leaves a directory that looks installed.
            var staging = target + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                byte[] bytes;
                try
                {
                    bytes = await _httpClient.GetByteArrayAsync(url);
                }
                catch (Exception ex)
                {
                    throw new TesseraeToolchainException($"Could not download Transpose.Compiler {version} for {rid} from {url}: {ex.Message}");
                }

                using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
                {
                    // tools/<tfm>/<rid>/…: take the newest target framework the package has.
                    var prefix = zip.Entries
                        .Select(e => e.FullName.Split('/'))
                        .Where(p => p.Length > 3 && p[0] == "tools" && string.Equals(p[2], rid, StringComparison.OrdinalIgnoreCase))
                        .Select(p => p[0] + "/" + p[1] + "/" + p[2] + "/")
                        .Distinct()
                        .OrderByDescending(p => p, StringComparer.Ordinal)
                        .FirstOrDefault()
                        ?? throw new TesseraeToolchainException($"Transpose.Compiler {version} has no tools/*/{rid}/ folder.");

                    foreach (var entry in zip.Entries)
                    {
                        if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || entry.FullName.EndsWith("/")) continue;
                        var dest = Path.GetFullPath(Path.Combine(staging, entry.FullName.Substring(prefix.Length)));
                        if (!dest.StartsWith(Path.GetFullPath(staging) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        entry.ExtractToFile(dest, overwrite: true);
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target));
                try
                {
                    Directory.Move(staging, target);
                }
                catch (IOException) when (File.Exists(Path.Combine(target, "tps.dll")))
                {
                    // Another neko process installed it first.
                }

                Console.WriteLine($"Installed Transpose {version} in {sw.Elapsed.TotalSeconds:n1}s ({target})");
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { /* best effort */ }
            }
        }

        internal sealed class RunResult
        {
            public int ExitCode { get; init; }
            public string Output { get; init; }
            public bool Success => ExitCode == 0;
        }

        /// <summary>Runs <c>tps</c> with <paramref name="args"/> in <paramref name="workingDirectory"/>.</summary>
        internal static async Task<RunResult> RunAsync(string tpsDll, string workingDirectory, params string[] args)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add(tpsDll);
            foreach (var a in args) startInfo.ArgumentList.Add(a);

            // The tool targets the .NET it was released for. Let it run on a newer major
            // when that one is missing, as Neko itself may run on .NET 11 alone.
            startInfo.Environment["DOTNET_ROLL_FORWARD"] = "Major";

            using var process = Process.Start(startInfo) ?? throw new TesseraeToolchainException("Could not start `dotnet` to run the Transpose compiler.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            var output = new StringBuilder();
            output.Append(await stdout);
            var err = await stderr;
            if (err.Length > 0) output.AppendLine().Append(err);

            return new RunResult { ExitCode = process.ExitCode, Output = output.ToString() };
        }

        /// <summary>
        /// The lines of a failed run worth showing: its errors, with the scratch project's path cut
        /// off so a sample's error reads <c>App.cs(3,5): error CS0103: …</c>. The whole output when
        /// no line is an error.
        /// </summary>
        internal static string Errors(string output, string projectDirectory)
        {
            var lines = (output ?? string.Empty)
                .Split('\n')
                .Select(l => l.TrimEnd('\r'))
                .Where(l => l.Contains(": error ", StringComparison.Ordinal))
                .Distinct()
                .ToList();

            var text = lines.Count > 0 ? string.Join(Environment.NewLine, lines) : (output ?? string.Empty).Trim();

            if (!string.IsNullOrEmpty(projectDirectory))
            {
                var full = Path.GetFullPath(projectDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                text = text.Replace(full, string.Empty);
            }

            return text;
        }
    }
}
