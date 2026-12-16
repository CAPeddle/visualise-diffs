using Vdiff.Core.Model;

namespace Vdiff.Core.Diff;

internal static class EdgeDiffer
{
    internal static (IReadOnlyList<EdgeDiff> Rows, EdgeCounts Counts) Compare(
        IReadOnlyList<EdgeModel> before, IReadOnlyList<EdgeModel> after, IReadOnlyList<TypeRenameMatch> renames)
    {
        var remap = renames.ToDictionary(r => new TypeRef(r.Before.Language, r.Before.Id),
            r => new TypeRef(r.After.Language, r.After.Id));
        var pairs = new SortedDictionary<EdgeModel, Pair>(Canonical.EdgeIdentity);
        foreach (var original in before)
        {
            var from = remap.GetValueOrDefault(original.From, original.From);
            var to = original.To is { } target ? remap.GetValueOrDefault(target, target) : null;
            var mapped = from != original.From || to != original.To;
            var edge = mapped ? original with { From = from, To = to } : original;
            var pair = pairs.GetValueOrDefault(edge);
            pairs[edge] = pair with { Before = Choose(pair.Before, new Candidate(edge, mapped)) };
        }

        foreach (var edge in after)
        {
            var pair = pairs.GetValueOrDefault(edge);
            pairs[edge] = pair with { After = Choose(pair.After, new Candidate(edge, Mapped: false)) };
        }

        var rows = new List<EdgeDiff>();
        var added = 0;
        var removed = 0;
        var modified = 0;
        var renamed = 0;
        var unchanged = 0;
        foreach (var (beforeEdge, afterEdge) in pairs.Values)
        {
            if (beforeEdge is not { } old)
            {
                if (afterEdge is not { } addition)
                {
                    throw new InvalidOperationException("an indexed edge must exist on at least one side");
                }

                rows.Add(WithTarget(addition.Edge, States.Added));
                added++;
            }
            else if (afterEdge is not { } next)
            {
                rows.Add(WithTarget(old.Edge, States.Removed));
                removed++;
            }
            else if (old.Edge.To != next.Edge.To)
            {
                var edge = next.Edge;
                rows.Add(new EdgeDiff(edge.Kind, edge.From, null, old.Edge.To, edge.To, edge.ToName, edge.Via, States.Modified));
                modified++;
            }
            else if (old.Mapped)
            {
                rows.Add(WithTarget(next.Edge, States.Renamed));
                renamed++;
            }
            else
            {
                unchanged++;
            }
        }

        return (rows, new EdgeCounts(added, removed, modified, renamed, unchanged));
    }

    static EdgeDiff WithTarget(EdgeModel edge, string state) =>
        new(edge.Kind, edge.From, edge.To, null, null, edge.ToName, edge.Via, state);

    static Candidate Choose(Candidate? existing, Candidate next)
    {
        if (existing is not { } current)
        {
            return next;
        }

        // Identical normalized representatives retain evidence that either original endpoint moved.
        if (next.Edge == current.Edge)
        {
            return next.Mapped ? next : current;
        }

        return Canonical.Edges.Compare(next.Edge, current.Edge) < 0 ? next : current;
    }

    readonly record struct Candidate(EdgeModel Edge, bool Mapped);
    readonly record struct Pair(Candidate? Before, Candidate? After);
}
