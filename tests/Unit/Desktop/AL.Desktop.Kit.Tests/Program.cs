var checks = new CheckList();
checks.Add("theme colors", ThemeColorChecks.Run);
checks.Add("appearance is resolved from preferences", AppearanceResolverChecks.Run);
checks.Add("button states", ButtonStateChecks.Run);
checks.Add("notice log", NoticeLogChecks.Run);
return await checks.RunAsync(args);
