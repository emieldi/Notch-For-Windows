using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Notch.Core;
using ActivityKind = Notch.Core.ActivityKind;

// Hook input is never retained. The notify adapter preserves an existing notify command.
var payload = args.FirstOrDefault(a => a.StartsWith('{'));
try
{
    payload ??= await Console.In.ReadToEndAsync();
    var e = CodexEventParser.Parse(payload,DateTimeOffset.UtcNow);
    if(e is not null)
    {
        var destinationFile=Path.Combine(AppContext.BaseDirectory,"event-directory.txt");
        var installedDestination=File.Exists(destinationFile) ? (await File.ReadAllTextAsync(destinationFile)).Trim() : null;
        var folder=Environment.GetEnvironmentVariable("NOTCH_EVENT_DIRECTORY")
            ?? (installedDestination is not null && Path.IsPathFullyQualified(installedDestination) ? installedDestination : null)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Notch","CodexEvents");
        Directory.CreateDirectory(folder);
        var temp=Path.Combine(folder,e.EventId+".tmp");
        await File.WriteAllTextAsync(temp,JsonSerializer.Serialize(e,new JsonSerializerOptions { Converters={new JsonStringEnumConverter()} }));
        File.Move(temp,Path.Combine(folder,e.EventId+".json"));
        if(e.EventKind==ActivityKind.Stop) Console.Write("{}");
    }
}
catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { }
finally
{
    var index=Array.IndexOf(args,"--forward-config");
    if(index>=0 && index+1<args.Length && payload is not null)
    {
        try
        {
            var command=JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(args[index+1]));
            if(command is { Length: >0 } && !string.Equals(Path.GetFullPath(command[0]),Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
            {
                var start=new ProcessStartInfo(command[0]) { UseShellExecute=false,CreateNoWindow=true };
                foreach(var arg in command.Skip(1)) start.ArgumentList.Add(arg);
                start.ArgumentList.Add(payload); // Preserve the previous callback contract, in memory only.
                using var process=Process.Start(start);
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                if(process is not null) await process.WaitForExitAsync(timeout.Token);
            }
        }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OperationCanceledException or System.ComponentModel.Win32Exception) { }
    }
}
