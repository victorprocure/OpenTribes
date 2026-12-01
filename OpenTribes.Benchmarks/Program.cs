namespace OpenTribes.Benchmarks;

using BenchmarkDotNet.Running;

/// <summary>Runs the microbenchmarks of the assembly. Pass <c>--filter '*Name*'</c> to pick some.</summary>
public static class Program
{
    /// <summary>The entry point.</summary>
    /// <param name="args">The BenchmarkDotNet command line.</param>
    /// <returns>The exit code.</returns>
    public static int Main(string[] args)
    {
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
        return 0;
    }
}
