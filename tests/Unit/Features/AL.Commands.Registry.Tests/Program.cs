using AL.Commands;

// Desktop also checks the actual view catalog against the schema.
string[] themes = ["Carbon", "Midnight", "Arctic", "Forest", "Ember", "Paper", "Contrast", "OLED"];
var registry = CapabilityRegistry.ForDesktop(themes);
if (args is ["--schema"])
{
    Console.WriteLine(registry.ExportSchema());
    return 0;
}

var checks = new CheckList();
checks.Add("desktop capabilities and their schema", () => RegistryChecks.Run(registry, themes));
checks.Add("dispatcher validates, writes and reads back", () => DispatcherChecks.RunAsync(registry));
checks.Add("command history kept in memory", () => HistoryChecks.Run(registry));
checks.Add("command catalog", () => CatalogChecks.Run(registry));
return await checks.RunAsync(args);
