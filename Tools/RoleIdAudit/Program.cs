using ScpModdedRole.RoleIdAudit;

if (args.Length < 3)
{
    Console.Error.WriteLine("RoleIdAudit <server Managed folder> <modded client folder> <report.md>");
    return 2;
}

var report = new Report(new Audit(args[0]), new NativeMethods(args[1]));
File.WriteAllText(args[2], report.Write());
Console.WriteLine(report.Summary);
return 0;
