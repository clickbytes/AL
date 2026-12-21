using AL.Desktop;

internal static class WorkspaceReadPresenterChecks
{
    internal static void Run()
    {
        var catalog = new WorkspaceCatalogPresenter();
        var selection = Guid.NewGuid();
        var list = catalog.BeginList();
        var firstPreview = catalog.BeginPreview();
        var selectedPreview = catalog.BeginPreview();
        if (catalog.IsCurrent(firstPreview, selection, selection, true) ||
            !catalog.IsCurrent(selectedPreview, selection, selection, true) ||
            catalog.IsCurrent(selectedPreview, selection, Guid.NewGuid(), true))
            throw new InvalidOperationException("Catalog preview did not reject stale selection results.");
        catalog.Close();
        if (catalog.IsCurrent(selectedPreview, selection, selection, true) || catalog.IsCurrent(list))
            throw new InvalidOperationException("Catalog read completed after the view closed.");

        var layouts = new WorkspaceLayoutsPresenter();
        var oldList = layouts.BeginList();
        var oldPreview = layouts.BeginPreview();
        var currentList = layouts.BeginList();
        var currentPreview = layouts.BeginPreview();
        if (layouts.IsCurrentList(oldList) || layouts.IsCurrentPreview(oldPreview) ||
            !layouts.IsCurrentList(currentList) || !layouts.IsCurrentPreview(currentPreview))
            throw new InvalidOperationException("Layout list and preview revisions were not independent.");
        layouts.Close();
        if (layouts.IsCurrentList(currentList) || layouts.IsCurrentPreview(currentPreview))
            throw new InvalidOperationException("Layout read completed after the view closed.");
    }
}
