namespace OpenTribes.Core;

using System.Runtime.ExceptionServices;

/// <summary>Runs a program's main loop on a thread whose stack holds the deepest script the interpreter allows.</summary>
/// <remarks>The script depth limit (<c>Interpreter.MaxDepth</c>) needs about 2 MB of stack in a Release build and 3 MB in a Debug build. Linux and macOS give the main thread 8 MB, so the loop stays on it. Windows gives the main thread 1 to 1.5 MB, so there the loop runs on a thread of <see cref="StackBytes"/> bytes.</remarks>
public static class MainLoopThread
{
    /// <summary>The stack size of the thread on Windows.</summary>
    public const int StackBytes = 8 * 1024 * 1024;

    /// <summary>Runs the main loop.</summary>
    /// <param name="body">The main loop. It returns the process exit code.</param>
    /// <returns>The exit code of <paramref name="body"/>.</returns>
    public static int Run(Func<int> body) => OperatingSystem.IsWindows() ? OnThread(body) : body();

    /// <summary>Runs the main loop on a thread of <see cref="StackBytes"/> bytes and waits for it. An exception it throws is thrown again here.</summary>
    /// <param name="body">The main loop.</param>
    /// <returns>The exit code of <paramref name="body"/>.</returns>
    public static int OnThread(Func<int> body)
    {
        var code = 0;
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                code = body();
            }
            catch (Exception e)
            {
                error = ExceptionDispatchInfo.Capture(e);
            }
        }, StackBytes)
        { Name = "main" };
        t.Start();
        t.Join();
        error?.Throw();
        return code;
    }
}
