using OBDetektiv.Core;

internal static class AppPathChecks
{
    internal static void Run(Action<bool,string> check)
    {
        string local=Path.Combine(Path.GetTempPath(),"obdetektiv-paths-"+Guid.NewGuid().ToString("N"));
        try
        {
            string legacy=Path.Combine(local,"AutoDiag");
            Directory.CreateDirectory(Path.Combine(legacy,"private"));
            File.WriteAllText(Path.Combine(legacy,"history.db"),"legacy-db");
            File.WriteAllText(Path.Combine(legacy,"private","backup.db"),"legacy-backup");
            string root=AppPaths.PrepareRoot(local);
            check(root==Path.Combine(local,"OBDetektiv") &&
                File.ReadAllText(Path.Combine(root,"history.db"))=="legacy-db" &&
                File.ReadAllText(Path.Combine(root,"private","backup.db"))=="legacy-backup" &&
                File.Exists(Path.Combine(root,"MIGRATED-FROM-AUTODIAG.txt")),"Legacy AutoDiag data copied into the OBDetektiv folder");
            check(File.ReadAllText(Path.Combine(legacy,"history.db"))=="legacy-db" &&
                !Directory.EnumerateDirectories(local,"OBDetektiv.migrating-*").Any(),"Legacy folder untouched and no staging folder left");
            File.WriteAllText(Path.Combine(root,"history.db"),"new-db");
            File.WriteAllText(Path.Combine(legacy,"history.db"),"changed-legacy");
            AppPaths.PrepareRoot(local);
            check(File.ReadAllText(Path.Combine(root,"history.db"))=="new-db","Existing OBDetektiv folder is never overwritten by a second migration");
            string collision = Path.Combine(local, "blocked");
            string oldData = Directory.CreateDirectory(Path.Combine(collision, AppPaths.LegacyFolderName)).FullName;
            string source = Path.Combine(oldData, "history.db");
            File.WriteAllText(source, "original");
            string target = Path.Combine(collision, AppPaths.FolderName);
            File.WriteAllText(target, "reserved");
            check(AppPaths.PrepareRoot(collision) == target && File.ReadAllText(target) == "reserved" &&
                File.ReadAllText(source) == "original" && AppPaths.MigrationNote?.Contains("fehlgeschlagen") == true &&
                !Directory.EnumerateDirectories(collision, "*.migrating-*").Any(),
                "A failed migration removes only its staging copy and retains both originals");
            File.Delete(target);
            check(AppPaths.PrepareRoot(collision) == target && File.ReadAllText(Path.Combine(target, "history.db")) == "original" &&
                File.ReadAllText(source) == "original", "A later migration can succeed after resolving a path collision");
            string fresh=Path.Combine(local,"fresh");
            Directory.CreateDirectory(fresh);
            check(AppPaths.PrepareRoot(fresh)==Path.Combine(fresh,"OBDetektiv") && !Directory.Exists(Path.Combine(fresh,"OBDetektiv")),
                "Without legacy data no folder is created ahead of use");
            check(AppPaths.AdapterMutex=="AutoDiag.J2534.Probe.v1","Adapter mutex name stays compatible with AutoDiag builds");
        }
        finally{Directory.Delete(local,true);}
    }
}
