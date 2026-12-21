namespace AL.Desktop;

internal sealed class WorkspaceCatalogPresenter
{
    private long revision;

    internal long BeginList() => ++revision;
    internal long BeginPreview() => ++revision;
    internal bool IsCurrent(long request) => request == revision;
    internal bool IsCurrent(long request, Guid expectedSelection, Guid? selected, bool attached) =>
        request == revision && attached && selected == expectedSelection;
    internal void Close() => revision++;
}

internal sealed class WorkspaceLayoutsPresenter
{
    private long listRevision;
    private long previewRevision;

    internal long BeginList()
    {
        previewRevision++;
        return ++listRevision;
    }

    internal long BeginPreview() => ++previewRevision;
    internal long CurrentPreviewRevision => previewRevision;
    internal bool IsCurrentList(long request) => request == listRevision;
    internal bool IsCurrentPreview(long request) => request == previewRevision;
    internal void Close()
    {
        listRevision++;
        previewRevision++;
    }
}
