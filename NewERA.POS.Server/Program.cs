using System.ServiceProcess;
using System.Text;
using Microsoft.Data.Sqlite;
using NewERA.POS.Server;

const string Usage = """
    NewERA-POS-Server                                   run the server
    NewERA-POS-Server import <host folder> [<second>]   one-time import of the old POS folders
    NewERA-POS-Server backup <file>                     copy the database; safe while the server runs
    NewERA-POS-Server restore <file>                    replace the database; stop the service first
    Options: --db <path>   --urls http://*:5080
    """;

var words = new List<string>();
var databasePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NewERA POS", "pos.db");
// All addresses, IPv4 and IPv6, so that "localhost" on the host connects at once.
var url = "http://*:5080";
for (var index = 0; index < args.Length; index++)
{
    if (args[index] == "--db" && index + 1 < args.Length) databasePath = args[++index];
    else if (args[index] == "--urls" && index + 1 < args.Length) url = args[++index];
    else words.Add(args[index]);
}

if (words.Count == 0)
{
    PosServer.Build(new PosStore(databasePath), url).Run();
    return 0;
}

Console.OutputEncoding = Encoding.UTF8;
try
{
    switch (words[0])
    {
        case "import" when words.Count is 2 or 3:
        {
            RequireStopped();
            var report = new PosStore(databasePath).Import(words[1], words.Count == 3 ? words[2] : null);
            var lines = report.Notes.Append($"Imported {report.MenuItems} dishes in {report.Categories} categories and " +
                $"{report.Orders} orders, {report.Unpaid} of them unpaid.").ToList();
            lines.ForEach(Console.WriteLine);
            var saved = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, "import-report.txt");
            File.WriteAllLines(saved, lines);
            Console.WriteLine($"This report is saved in {saved}");
            return 0;
        }
        case "backup" when words.Count == 2:
            if (!File.Exists(databasePath)) throw new InvalidOperationException($"There is no database at {databasePath}");
            if (File.Exists(words[1])) throw new InvalidOperationException($"{words[1]} already exists. Choose a new file name.");
            DatabaseFiles.Copy(databasePath, words[1]);
            Console.WriteLine($"Backed up to {Path.GetFullPath(words[1])}");
            return 0;
        case "restore" when words.Count == 2:
            RequireStopped();
            var kept = DatabaseFiles.Restore(words[1], databasePath);
            Console.WriteLine($"Restored {words[1]}." + (kept == null ? "" : $" The database it replaced is kept as {kept}"));
            return 0;
        default:
            Console.WriteLine(Usage);
            return 2;
    }
}
catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SqliteException or ArgumentException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static void RequireStopped()
{
    var service = ServiceController.GetServices().FirstOrDefault(s => s.ServiceName == PosServer.ServiceName);
    if (service != null && service.Status != ServiceControllerStatus.Stopped)
        throw new InvalidOperationException($"Stop the server first: Stop-Service {PosServer.ServiceName}");
}
