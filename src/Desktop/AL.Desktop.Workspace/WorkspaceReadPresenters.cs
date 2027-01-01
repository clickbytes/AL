namespace AL.Desktop;

internal sealed class WorkspaceCatalogPresenter
{
    // The list and the preview count apart: a selection while the list is read must not drop the new list.
    private long listRevision;
    private long previewRevision;

    internal long BeginList() => ++listRevision;
    internal long BeginPreview() => ++previewRevision;
    internal bool IsCurrent(long request) => request == listRevision;
    internal bool IsCurrent(long request, Guid expectedSelection, Guid? selected, bool attached) =>
        request == previewRevision && attached && selected == expectedSelection;
    internal void Close()
    {
        listRevision++;
        previewRevision++;
    }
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
