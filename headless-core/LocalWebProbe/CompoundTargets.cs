using Confectory.Headless.Core;

internal sealed class CompoundTargets
{
    readonly RevisionTarget? group;
    readonly RevisionTarget[] children;
    readonly HashSet<RevisionTarget> childSet;

    public CompoundTargets(OverlayCompound? compound, IEnumerable<RevisionTarget> targets)
    {
        group = compound is null ? null : new(compound.ObjectId, compound.TargetCell);
        children = group is null ? [] : targets.Where(target =>
            target.ObjectId == group.ObjectId && target.FieldId.StartsWith("node:" + group.FieldId + "/", StringComparison.Ordinal))
            .OrderBy(target => target.FieldId, StringComparer.Ordinal).ToArray();
        childSet = children.ToHashSet();
    }

    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target) =>
        target == group ? children : childSet.Contains(target) ? [group!] : [];

    public bool Available(RevisionTarget target, Func<RevisionTarget, RevisionValue> get) =>
        !childSet.Contains(target) || get(group!).Value.GetBoolean();

    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state)
    {
        bool structural = group is not null && commit.Changes.Any(change => change.Target == group);
        return commit.Changes.All(change => Available(change.Target, target => state[target])) &&
            (!structural || !commit.Changes.Any(change => childSet.Contains(change.Target)));
    }
}
