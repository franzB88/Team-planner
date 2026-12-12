namespace TeamPlanner.Api.OpTasks;

/// <summary>
/// The departments of a tenant as a tree (Franz, 2026-11-12: departments have sub-departments,
/// e.g. Engineering › Process &amp; Painting Engineering › Painting Engineering).
/// </summary>
public sealed class DepartmentTree
{
    /// <summary>Separator of the names in <see cref="Path"/>.</summary>
    public const string Separator = " › ";

    private readonly Dictionary<Guid, Department> byId;
    private readonly ILookup<Guid?, Department> children;

    private DepartmentTree(IReadOnlyCollection<Department> departments)
    {
        byId = departments.ToDictionary(d => d.Id);
        // A parent that is not in the list (should not happen) makes its children top-level ones.
        children = departments.ToLookup(d => d.ParentId is { } p && byId.ContainsKey(p) ? d.ParentId : null);
        var ordered = new List<Department>();
        void Walk(Guid? parent)
        {
            foreach (var d in children[parent].OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                ordered.Add(d);
                Walk(d.Id);
            }
        }
        Walk(null);
        Ordered = ordered;
    }

    public static DepartmentTree Of(IReadOnlyCollection<Department> departments) => new(departments);

    /// <summary>Every department followed by its sub-departments, each level sorted by name.</summary>
    public IReadOnlyList<Department> Ordered { get; }

    /// <summary>"Engineering › Robots &amp; Material Supply Engineering › Electrical"; null for an unknown id.</summary>
    public string? Path(Guid id) => byId.ContainsKey(id) ? string.Join(Separator, Chain(id).Select(d => d.Name)) : null;

    /// <summary>The ids of the department and its parents, top-level first (the order of <see cref="Path"/>).</summary>
    public IReadOnlyList<Guid> Lineage(Guid id) => Chain(id).Select(d => d.Id).ToList();

    /// <summary>0 for a top-level department.</summary>
    public int Depth(Guid id) => Math.Max(0, Chain(id).Count - 1);

    // The department and its parents, top-level first.
    private List<Department> Chain(Guid id)
    {
        var chain = new List<Department>();
        for (var d = byId.GetValueOrDefault(id); d is not null && chain.Count <= byId.Count; d = d.ParentId is { } p ? byId.GetValueOrDefault(p) : null)
            chain.Add(d);
        chain.Reverse();
        return chain;
    }

    /// <summary>The given departments and all departments below them.</summary>
    public HashSet<Guid> WithDescendants(IEnumerable<Guid> ids)
    {
        var result = new HashSet<Guid>();
        var queue = new Queue<Guid>(ids.Where(byId.ContainsKey));
        while (queue.TryDequeue(out var id))
        {
            if (!result.Add(id)) continue;
            foreach (var child in children[id]) queue.Enqueue(child.Id);
        }
        return result;
    }
}
