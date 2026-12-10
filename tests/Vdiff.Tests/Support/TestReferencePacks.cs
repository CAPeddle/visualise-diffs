using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Vdiff.Core.Extraction.CSharp;

namespace Vdiff.Tests.Support;

/// <summary>
/// Hermetic reference packs for every test (04-15). When <c>VDIFF_REFPACK_CACHE</c> is unset, a temporary cache
/// entry for <c>net10.0</c> is built from the managed assemblies of the running runtime's directory (PE metadata
/// only, native files skipped) and the cache and offline variables are set, so a test that extracts C# never
/// downloads and never depends on what is installed on the machine. When the variable is already set, as in a
/// private run against a real cache, nothing is touched.
/// </summary>
internal static class TestReferencePacks
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ReferencePacks.CacheVariable)))
        {
            return;
        }

        var pin = ReferencePacks.Pins.Single(p => p.Tfm == "net10.0");
        var cacheRoot = Path.Combine(Path.GetTempPath(), "vdiff-test-refpacks-" + Guid.NewGuid().ToString("N"));
        var entry = ReferencePacks.EntryDirectory(cacheRoot, pin);
        var folder = Path.Combine(entry, pin.Folder.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(folder);
        foreach (var dll in Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll").Where(IsManaged))
        {
            File.Copy(dll, Path.Combine(folder, Path.GetFileName(dll)));
        }

        File.WriteAllBytes(Path.Combine(entry, ReferencePacks.CompleteMarker), []);

        Environment.SetEnvironmentVariable(ReferencePacks.CacheVariable, cacheRoot);
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ReferencePacks.OfflineVariable)))
        {
            Environment.SetEnvironmentVariable(ReferencePacks.OfflineVariable, "1");
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(cacheRoot, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A temp directory that cannot be removed is left for the operating system to clean.
            }
        };
    }

    static bool IsManaged(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            return reader.HasMetadata;
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
