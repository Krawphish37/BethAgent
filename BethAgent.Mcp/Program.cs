using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

namespace BethAgent.Mcp;

/// <summary>
/// The MCP front door to the BethAgent service (2026-11-07). One small adapter per Claude session. It never reads a
/// plugin: it starts the service if needed, passes each tool call to it (several at once), and returns the answer.
/// stdout carries MCP messages only; anything else goes to stderr, so a stray line can't corrupt the channel.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // Protect the protocol channel: anything written with Console.Write goes to stderr.
        var realOut = Console.Out;
        Console.SetOut(Console.Error);
        // Pipe connects block a thread each while they wait: start with enough threads for many calls at once
        ThreadPool.SetMinThreads(128, 128);
        Bridge.Home = FindHome(args);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine("[bethagent-mcp] crash: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { Console.Error.WriteLine("[bethagent-mcp] " + e.Exception.GetBaseException().Message); e.SetObserved(); };

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = Array.Empty<string>(), ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        var server = builder.Services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new Implementation { Name = "bethagent", Version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?" };
                o.ServerInstructions = NewTools.Instructions;
            })
            .WithStdioServerTransport();
        server.WithTools<NewTools>();
        try
        {
            await builder.Build().RunAsync();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[bethagent-mcp] stopped: " + e);
            return 1;
        }
        finally { GC.KeepAlive(realOut); }
    }

    /// <summary>BethAgent's home: --home, BETHAGENT_HOME, or the folder above this adapter that holds bethagent.home.</summary>
    static string FindHome(string[] args)
    {
        int i = Array.FindIndex(args, a => a.Equals("--home", StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < args.Length && Directory.Exists(args[i + 1])) return Path.GetFullPath(args[i + 1]);
        string? env = Environment.GetEnvironmentVariable("BETHAGENT_HOME");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env)) return Path.GetFullPath(env);
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "bethagent.home"))) return dir.FullName; // the folder above bin\
            dir = dir.Parent;
        }
        // Not found: tools then answer that the engine wasn't found here, and to pass --home
        return Path.GetFullPath(AppContext.BaseDirectory);
    }
}
