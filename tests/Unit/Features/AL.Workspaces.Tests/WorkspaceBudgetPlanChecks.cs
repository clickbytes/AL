using AL.Workspaces;

internal static class WorkspaceBudgetPlanChecks
{
    internal static void Run()
    {
        var firstLink = new WorkspaceSessionLink(Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Guid.Parse("00000000-0000-0000-0000-000000000011"));
        var secondLink = new WorkspaceSessionLink(Guid.Parse("00000000-0000-0000-0000-000000000002"),
            Guid.Parse("00000000-0000-0000-0000-000000000012"));
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var first = new WorkspaceBudgetScreen(firstId, [firstLink, firstLink, secondLink]);
        var second = new WorkspaceBudgetScreen(secondId, [firstLink]);
        const int Default = 500;
        const int Maximum = 4000;

        WorkspaceBudgetPlanResult Plan(int? session, IReadOnlyDictionary<Guid, int>? screens = null,
            IReadOnlyDictionary<WorkspaceSessionLink, int>? terminals = null, int? defaultLimit = Default,
            WorkspaceBudgetAllocationSource defaultSource = WorkspaceBudgetAllocationSource.Settings) =>
            WorkspaceBudgetPlanner.Plan([first, second],
                new WorkspaceBudget("", session, screens ?? new Dictionary<Guid, int>())
                {
                    Terminals = terminals ?? new Dictionary<WorkspaceSessionLink, int>()
                },
                defaultLimit, Maximum, defaultSource);

        var rounded = Plan(501);
        Check(rounded.Issue is null && rounded.Allocations.Length == 2 &&
            rounded.Allocations.Single(item => item.Terminal == firstLink).BasisPoints == 251 &&
            rounded.Allocations.Single(item => item.Terminal == secondLink).BasisPoints == 250,
            "session shares deduplicate links and allocate remainder in stable identity order");

        var capped = Plan(10000);
        Check(capped.Allocations.All(item => item.BasisPoints == Maximum &&
            item.Reason is { Source: WorkspaceBudgetAllocationSource.Session, HostCapApplied: true }),
            "explicit maximum caps every session share");

        var defaults = Plan(null);
        Check(defaults.Allocations.All(item => item.BasisPoints == Default &&
            item.Reason.Source == WorkspaceBudgetAllocationSource.Settings),
            "settings default applies to each unique terminal");

        var projectDefault = Plan(null, defaultLimit: 700,
            defaultSource: WorkspaceBudgetAllocationSource.Project);
        Check(projectDefault.Allocations.All(item => item.BasisPoints == 700 &&
            item.Reason.Source == WorkspaceBudgetAllocationSource.Project),
            "project default carries a project allocation reason");

        var screenCap = Plan(null, new Dictionary<Guid, int> { [secondId] = 122 });
        Check(screenCap.Allocations.Single(item => item.Terminal == firstLink) is
                { BasisPoints: 122, Reason.Source: WorkspaceBudgetAllocationSource.Screen } &&
            screenCap.Allocations.Single(item => item.Terminal == secondLink).BasisPoints == Default,
            "screen cap applies to unique terminals visible on that screen");

        var nestedCaps = Plan(600, new Dictionary<Guid, int> { [secondId] = 150 });
        Check(nestedCaps.Allocations.Single(item => item.Terminal == firstLink).BasisPoints == 150 &&
            nestedCaps.Allocations.Single(item => item.Terminal == firstLink).Reason.Source ==
                WorkspaceBudgetAllocationSource.Screen &&
            nestedCaps.Allocations.Single(item => item.Terminal == secondLink).BasisPoints == 300 &&
            nestedCaps.Allocations.Single(item => item.Terminal == secondLink).Reason.Source ==
                WorkspaceBudgetAllocationSource.Session,
            "screen and session ceilings compose using the tightest share");

        var overrides = Plan(800, new Dictionary<Guid, int> { [firstId] = 120, [secondId] = 150 },
            new Dictionary<WorkspaceSessionLink, int> { [firstLink] = 400, [secondLink] = 20 }, defaultLimit: 50);
        Check(overrides.Allocations.Single(item => item.Terminal == firstLink) is
                { BasisPoints: 60, Reason.Source: WorkspaceBudgetAllocationSource.Terminal,
                    Reason.CappedBy.Source: WorkspaceBudgetAllocationSource.Screen } &&
            overrides.Allocations.Single(item => item.Terminal == secondLink) is
                { BasisPoints: 20, Reason.Source: WorkspaceBudgetAllocationSource.Terminal, Reason.CappedBy: null },
            "terminal overrides preserve the tightest group ceiling and limiting reason");

        var insufficientSession = Plan(1);
        Check(insufficientSession is
                { Allocations.Length: 0, Issue: { Kind: WorkspaceBudgetPlanIssueKind.InsufficientBudget,
                    Source: WorkspaceBudgetAllocationSource.Session, MinimumBasisPoints: 2 } },
            "session budgets below one basis point per terminal report insufficiency");
        var insufficientScreen = Plan(null, new Dictionary<Guid, int> { [firstId] = 1 });
        Check(insufficientScreen.Issue is
                { Kind: WorkspaceBudgetPlanIssueKind.InsufficientBudget,
                    Source: WorkspaceBudgetAllocationSource.Screen, MinimumBasisPoints: 2 },
            "screen budgets below one basis point per unique terminal report insufficiency");

        var unlimited = Plan(null, new Dictionary<Guid, int> { [secondId] = 150 }, defaultLimit: null);
        Check(unlimited.Allocations.Single(item => item.Terminal == firstLink).BasisPoints == 150 &&
            unlimited.Allocations.Single(item => item.Terminal == secondLink).BasisPoints is null,
            "without a default only a budget or an override limits a terminal");

        Console.WriteLine("PASS workspace CPU allocation, stable remainder, cap reasons and insufficient budget");
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
