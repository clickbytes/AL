var bench = args.Contains("--bench");
var memoryFirst = args.Contains("--memory-first");
if (!memoryFirst)
    SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
var root = TestFolder.Create("AL-Memory-");
var store = new StoreChecks(root.FullName, memoryFirst);
var checks = new CheckList();
checks.Add("scope, protection, retention, search, paging and reopening of one store", store.LifeOfTheStoreAsync);
checks.Add("a stale client cannot see or recreate revoked data", store.StaleClientAsync);
if (bench) checks.Add("activity benchmark", () => ActivityBenchmark.RunAsync(root.FullName, store.Projects));
var result = await checks.RunAsync(args.Where(arg => arg is not ("--bench" or "--memory-first")).ToArray());
if (result != 1) root.Remove();
return result;
