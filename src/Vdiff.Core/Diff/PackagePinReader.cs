using Vdiff.Core.Git;
using Vdiff.Core.Model;

namespace Vdiff.Core.Diff;

internal sealed record PackageRule(string Kind, string Path);

internal static class PackagePinReader
{
    internal static IReadOnlyList<PackageDiff> Compare(
        IReadOnlyList<PackageRule> rules, TreeListing baseListing, ExportResult baseExport,
        TreeListing headListing, ExportResult headExport) => [];
}
