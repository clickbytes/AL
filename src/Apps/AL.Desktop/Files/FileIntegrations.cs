namespace AL.Desktop;

/// <summary>Bind the visible Files selection to an explicit repository read or a reviewed, unsent draft.</summary>
internal sealed class FileIntegrations(IDialogs dialogs, IToolPicker picker, IActivity activity, INotices notices,
    Func<Func<bool>> captureAsk, Func<string, bool> offerDraft)
{
    private FileGit Git => field ??= new(dialogs, picker, activity);

    internal static string? MenuGroup(string? id) => id switch
    {
        "files.git" or "files.changes" or "files.history" or "files.diff" or "files.sendchanges" => "Git",
        "files.askpaths" or "files.explain" or "files.askchanges" => "Ask AL",
        "files.build" or "files.test" => ".NET project",
        _ => null
    };

    internal IEnumerable<WorkspaceCommand> Commands(FileContext context, string[] paths, bool hidden,
        Func<bool> current, Func<bool> access, FilesView view, Func<Handoff, Task> send)
    {
        if (context.Here is not { } folder) yield break;
        var ask = captureAsk();
        var file = context.Row is { IsFolder: false };
        var target = context.PathToCopy!;
        var subject = file ? "file excerpt" : "folder listing";
        var selection = !hidden && paths.Length != 0 && (!context.Recursive || paths.Length == 1);

        yield return Command("git", "Git status…", folder, "branch repository", () => ShowRepositoryAsync(false));
        yield return Command("changes", "Changed files…", folder, "git activity working tree", () => ShowRepositoryAsync(true));
        yield return Command("diff", "Git diff…", target, "staged unstaged patch", () => ShowPathAsync(false));
        yield return Command("history", "Git history…", target, "log commits", () => ShowPathAsync(true));
        yield return Command("sendchanges", "Send changes summary to…", folder, "git agent terminal", () => ChangesAsync(false));
        yield return Command("sendexcerpt", $"Send {subject} to…", target, "agent terminal context", () => ExplainAsync(false));
        if (ask())
        {
            if (selection)
                yield return Command("askpaths", "Ask AL about selected paths…", $"{paths.Length} selected",
                    "agent files draft", () => PrepareAsync(() => FileDraft.Selection(paths), true), true);
            yield return Command("explain", $"Ask AL to explain {subject}…", target, "draft local context",
                () => ExplainAsync(true), true);
            yield return Command("askchanges", "Ask AL about Git changes…", folder, "draft repository summary",
                () => ChangesAsync(true), true);
        }
        if (file && FileDraft.Dotnet(target, false) is { } build && FileDraft.Dotnet(target, true) is { } test)
        {
            yield return Command("build", "Draft dotnet build…", target, "compile project", () => ProjectAsync(build));
            yield return Command("test", "Draft dotnet test…", target, "tests project", () => ProjectAsync(test));
        }

        WorkspaceCommand Command(string id, string label, string path, string aliases, Func<Task> run, bool assistant = false) =>
            new WorkspaceCommand(label, "", () => view.ExecuteAsync(run), aliases, PaletteCategory.Files,
                path, Id: "files." + id).When(() => !view.Busy && current() && (!assistant || ask()));

        bool Check(bool assistant = false)
        {
            if (current() && (!assistant || ask())) return true;
            notices.Refuse(CommandAvailability.Outdated);
            return false;
        }

        async Task ShowRepositoryAsync(bool browse)
        {
            if (!await Git.ApproveAsync(context) || !Check()) return;
            var status = await Git.ReadAsync(folder);
            if (!Check()) return;
            view.ShowGit(status);
            if (Check()) await Git.ShowStatusAsync(status, browse, current);
        }

        async Task ShowPathAsync(bool history)
        {
            if (await Git.ApproveAsync(context) && Check()) await Git.ShowPathAsync(context, history, current);
        }

        async Task ChangesAsync(bool assistant)
        {
            if (!await Git.ApproveAsync(context) || !Check(assistant)) return;
            var status = await Git.ReadAsync(folder);
            if (!Check(assistant)) return;
            if (status.Changes.Length == 0) { notices.Post("No changed files.", NoticeSeverity.Information); return; }
            var draft = FileDraft.Excerpt($"Review the changes on {status.Branch}. Only file names and states are provided.",
                FileGit.Changes(status));
            await ReviewAsync(draft, assistant);
        }

        Task ExplainAsync(bool assistant) => PrepareAsync(() => FileDraft.Explain(context), assistant);

        async Task PrepareAsync(Func<string> read, bool assistant)
        {
            string text;
            using (activity.Begin("Preparing a local draft…")) text = await Task.Run(read);
            if (Check(assistant)) await ReviewAsync(text, assistant);
        }

        async Task ProjectAsync(string command)
        {
            LocalFiles.CheckFile(target);
            await ReviewAsync(command, false);
        }

        async Task ReviewAsync(string text, bool assistant)
        {
            var title = assistant ? "Review draft for Ask AL · Global" : "Review text for Send to…";
            if (!await AssistantReview.ShowAsync(dialogs, title, text, assistant ? "Open draft" : "Choose destination") ||
                !Check(assistant)) return;
            if (assistant)
            {
                if (!offerDraft(text)) notices.Refuse("Finish your current Ask AL draft or request, then try again.");
                return;
            }
            await send(new Handoff(text, StillAllowed: access));
        }
    }
}
