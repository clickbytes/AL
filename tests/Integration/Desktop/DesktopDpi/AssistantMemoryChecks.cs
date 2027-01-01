using AL.Desktop;
using AL.Memory;
using static SubstituteSessionHost;

/// <summary>Project memory is deleted only when the user asks for it, never because a file could not be read.</summary>
internal static class AssistantMemoryChecks
{
    internal static void Run()
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        var instance = Guid.NewGuid();
        var service = TestApplication.Services.Assistant;
        Wait(service.Closed);
        Environment.SetEnvironmentVariable(variable, instance.ToString("D"));
        var memory = AssistantOptions.Root;
        var workspace = Path.GetDirectoryName(WorkspaceStorage.LastWorkspacePath())!;
        try { Exercise(service, memory, workspace); }
        catch
        {
            Console.Error.WriteLine($"Memory fixtures retained at {memory} and {workspace}");
            throw;
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
        foreach (var root in new[] { memory, workspace })
            if (Path.GetFileName(root) == instance.ToString("N") && Directory.Exists(root))
                Directory.Delete(root, true);
    }

    private static void Exercise(AssistantService service, string memory, string workspace)
    {
        var catalog = WorkspaceStorage.Projects();
        var (a, b) = (catalog.Create("Alpha").Id, catalog.Create("Beta").Id);
        var both = new AssistantOptions([new(a, "Alpha", null, null), new(b, "Beta", null, null)], null, 90, false);
        Open(() => service.Ready, () =>
        {
            Wait(service.SaveAsync(both, service.Options, []));
            Wait(service.Store.AppendAsync([Decision("one", a), Decision("two", b)], default));
        });

        var settings = Path.Combine(memory, "settings.dat");
        var saved = File.ReadAllBytes(settings);
        File.WriteAllBytes(settings, [1, 2, 3]);
        Open(() => service.SettingsUnreadable && service.Coverage.Length > 0, () =>
        {
            Wait(service.SaveVoiceAsync(service.Voice with { Volume = 50 }, service.Voice));
            Check(File.ReadAllBytes(settings).Length == 3, "voice settings do not replace an unreadable selection");
            var only = both with { Projects = both.Projects[..1] };
            Wait(service.SaveAsync(only, service.Options, []));
            Check(!service.SettingsUnreadable && Decisions(a) == 1, "the selected project has its memory again");
            Wait(service.SaveAsync(both, service.Options, []));
            Check(Decisions(b) == 1, "a project left out after a failed read keeps its memory");
        });

        foreach (var file in Directory.GetFiles(workspace, "workspaces.db*")) File.Move(file, file + ".away");
        Open(() => service.Ready, () =>
            Check(service.Options.Projects.Length == 0 && AssistantOptions.Load().Ids.Length == 2,
                "a missing project list withholds access and keeps the selection"));
        foreach (var file in Directory.GetFiles(workspace, "*.away")) File.Move(file, file[..^5], overwrite: true);
        Open(() => service.Ready, () =>
        {
            Check(Decisions(a) == 1 && Decisions(b) == 1 && service.Voice.Volume == 50, "memory returns with the project list");
            var count = service.CountDecisionsAsync(a);
            Wait(count);
            Check(count.Result == 1 && ProjectDeletion.Question(1).Contains("1 saved decision and"), "the question states the loss");
            catalog.Delete(a);
            Wait(service.ForgetProjectAsync(a));
            Check(AssistantOptions.Load().Ids.SequenceEqual([b]) && Decisions(b) == 1, "the other project is untouched");
            Wait(service.Store.SetScopeAsync([a, b], 90, default));
            Check(Decisions(a) == 0, "a deleted project loses its memory");
        });
        Console.WriteLine("PASS Ask AL memory after unreadable settings, a missing project list and project deletion");

        int Decisions(Guid project)
        {
            var page = service.Store.QueryAsync(new([project], DateTimeOffset.MinValue, DateTimeOffset.MaxValue, Decisions: true), default);
            Wait(page);
            return page.Result.Items.Count;
        }

        void Open(Func<bool> ready, Action work)
        {
            var window = new object();
            service.Register(window, () => []);
            try
            {
                WaitUntil(ready, "memory opens");
                work();
            }
            finally { service.Release(window); }
            Wait(service.Closed);
        }
    }

    private static ActivityItem Decision(string key, Guid project) =>
        new(key, project, DateTimeOffset.UtcNow.AddMinutes(-5), "decision", "Keep " + key);

    private static void Wait(Task task)
    {
        WaitUntil(() => task.IsCompleted, "memory operation");
        task.GetAwaiter().GetResult();
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Ask AL memory: " + stage);
    }
}
