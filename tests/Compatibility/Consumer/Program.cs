using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using Compat.Api;

namespace Compat.Consumer;

// Usage: Consumer <expected public key token> <expected fixture framework name>
internal static class Program
{
    private static int Main(string[] args)
    {
        string expectedToken = args[0];
        string expectedFramework = args[1];
        Console.WriteLine($"greet={Greeter.Greet()} runtime={Environment.Version}");

        int failures = 0;
        Assembly api = typeof(Greeter).Assembly;
        AssemblyName coreReference = api.GetReferencedAssemblies().Single(r => r.Name == "Compat.Core");
        Assembly core = Assembly.Load(coreReference);
        failures += Check("Compat.Core reference", coreReference, expectedToken);
        foreach (Assembly assembly in new[] { api, core })
        {
            failures += Check(assembly.GetName().Name, assembly.GetName(), expectedToken);
            string framework = assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
            Console.WriteLine($"  framework={framework}");
            if (framework != expectedFramework)
            {
                failures++;
            }
        }

        Console.WriteLine(failures == 0 ? "CONSUMER OK" : $"CONSUMER FAILED ({failures})");
        return failures == 0 ? 0 : 1;
    }

    private static int Check(string label, AssemblyName name, string expectedToken)
    {
        string token = string.Concat((name.GetPublicKeyToken() ?? new byte[0]).Select(b => b.ToString("x2")));
        Console.WriteLine($"{label} {name.Version} token={token}");
        return token == expectedToken ? 0 : 1;
    }
}
