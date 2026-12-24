using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace Bastion.Windows.Processes;

/// <summary>
/// Starts a program with the signed-in user's own, non-elevated rights while Bastion runs
/// elevated. The token comes from the Windows shell (the process that owns the desktop),
/// the way Windows itself recommends for this, and is used only when it belongs to the
/// same account as Bastion and is not elevated itself. Otherwise starting fails with
/// <see cref="UserRightsUnavailableException"/> and nothing runs.
///
/// Flow: shell window → its process → its token, checked → a primary copy → the program,
/// created suspended with pipes for its output and a hidden console → resumed.
/// </summary>
internal sealed class ShellTokenProcessStarter : IProcessStarter
{
    #region Constants
    private const int PipeBufferSize = 64 * 1024;
    private const uint HideWindow = 0;
    #endregion

    #region Public Methods
    /// <summary>
    /// Every failure is a <see cref="UserRightsUnavailableException"/>, so a caller can never
    /// mistake it for a missing program.
    /// </summary>
    public StartedProcess Start(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, Encoding? outputEncoding)
    {
        try
        {
            return StartWithUserToken(fileName, arguments, environment, workingDirectory, outputEncoding);
        }
        catch (Win32Exception exception)
        {
            throw new UserRightsUnavailableException($"'{Path.GetFileName(fileName)}' could not be started with your own rights.", exception);
        }
        catch (ArgumentException exception)
        {
            throw new UserRightsUnavailableException($"'{Path.GetFileName(fileName)}' exited before it could be watched.", exception);
        }
    }
    #endregion

    #region Internal Methods
    /// <summary>
    /// Starts a windowed program, such as File Explorer, with the user's own rights and
    /// lets it run on its own: no pipes, no console, nothing to wait for. The arguments
    /// are passed exactly as given, because such programs read their own command line.
    /// </summary>
    internal static unsafe void StartWindowed(string fileName, string arguments)
    {
        try
        {
            using SafeFileHandle token = OpenUserToken();
            char[] commandLine = ($"\"{fileName}\" {arguments}" + '\0').ToCharArray();
            STARTUPINFOW startup = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
            PROCESS_INFORMATION information;

            fixed (char* application = fileName)
            fixed (char* command = commandLine)
            {
                if (TokenProcessNativeMethods.CreateProcessWithTokenW(token.DangerousGetHandle(), 0, application, command, 0, null, null, &startup, &information) == 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            PInvoke.CloseHandle(information.hThread);
            PInvoke.CloseHandle(information.hProcess);
        }
        catch (Win32Exception exception)
        {
            throw new UserRightsUnavailableException($"'{Path.GetFileName(fileName)}' could not be started with your own rights.", exception);
        }
    }
    #endregion

    #region Static Methods
    private static StartedProcess StartWithUserToken(string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, Encoding? outputEncoding)
    {
        using SafeFileHandle token = OpenUserToken();
        Encoding encoding = outputEncoding ?? Encoding.UTF8;

        CreateInheritablePipe(out SafeFileHandle outputRead, out SafeFileHandle outputWrite);
        CreateInheritablePipe(out SafeFileHandle errorRead, out SafeFileHandle errorWrite);
        CreateInheritablePipe(out SafeFileHandle inputRead, out SafeFileHandle inputWrite, true);

        try
        {
            Process process = CreateSuspended(token, fileName, arguments, environment, workingDirectory, inputRead, outputWrite, errorWrite);
            StreamReader output = new StreamReader(new FileStream(outputRead, FileAccess.Read, PipeBufferSize, false), encoding);
            StreamReader error = new StreamReader(new FileStream(errorRead, FileAccess.Read, PipeBufferSize, false), encoding);
            return new StartedProcess(process, output, error);
        }
        catch
        {
            outputRead.Dispose();
            errorRead.Dispose();
            throw;
        }
        finally
        {
            // The child holds its own copies; closing ours lets the reads end when it exits.
            outputWrite.Dispose();
            errorWrite.Dispose();
            inputRead.Dispose();
            inputWrite.Dispose();
        }
    }

    /// <summary>
    /// A primary token of the shell's process, refused when the shell runs as another
    /// account or is elevated itself.
    /// </summary>
    private static unsafe SafeFileHandle OpenUserToken()
    {
        HWND shellWindow = PInvoke.GetShellWindow();

        if (shellWindow.IsNull)
            throw new UserRightsUnavailableException("There is no Windows shell to take your own rights from.");

        uint processId;

        if (PInvoke.GetWindowThreadProcessId(shellWindow, &processId) == 0 || processId == 0)
            throw new UserRightsUnavailableException("The Windows shell's process could not be found.");

        using SafeFileHandle shellProcess = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);

        if (shellProcess.IsInvalid)
            throw new UserRightsUnavailableException("The Windows shell's process could not be opened.", new Win32Exception(Marshal.GetLastWin32Error()));

        if (!PInvoke.OpenProcessToken(shellProcess, TOKEN_ACCESS_MASK.TOKEN_DUPLICATE | TOKEN_ACCESS_MASK.TOKEN_QUERY, out SafeFileHandle shellToken))
            throw new UserRightsUnavailableException("The Windows shell's rights could not be read.", new Win32Exception(Marshal.GetLastWin32Error()));

        using (shellToken)
        {
            using SafeFileHandle ownProcess = PInvoke.GetCurrentProcess_SafeHandle();

            if (!PInvoke.OpenProcessToken(ownProcess, TOKEN_ACCESS_MASK.TOKEN_QUERY, out SafeFileHandle ownToken))
                throw new UserRightsUnavailableException("Bastion's own rights could not be read.", new Win32Exception(Marshal.GetLastWin32Error()));

            using (ownToken)
            {
                if (!IsSameUser(shellToken, ownToken))
                    throw new UserRightsUnavailableException("The Windows shell runs as another account.");
            }

            if (IsElevated(shellToken))
                throw new UserRightsUnavailableException("The Windows shell itself runs elevated, so there are no non-elevated rights to use.");

            const TOKEN_ACCESS_MASK primaryAccess = TOKEN_ACCESS_MASK.TOKEN_QUERY | TOKEN_ACCESS_MASK.TOKEN_DUPLICATE | TOKEN_ACCESS_MASK.TOKEN_ASSIGN_PRIMARY | TOKEN_ACCESS_MASK.TOKEN_ADJUST_DEFAULT | TOKEN_ACCESS_MASK.TOKEN_ADJUST_SESSIONID;

            if (!PInvoke.DuplicateTokenEx(shellToken, primaryAccess, null, SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation, TOKEN_TYPE.TokenPrimary, out SafeFileHandle primaryToken))
                throw new UserRightsUnavailableException("A copy of your own rights could not be made.", new Win32Exception(Marshal.GetLastWin32Error()));

            return primaryToken;
        }
    }

    private static unsafe bool IsElevated(SafeHandle token)
    {
        TOKEN_ELEVATION elevation = default;

        if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), out uint _))
            throw new UserRightsUnavailableException("The Windows shell's elevation could not be read.", new Win32Exception(Marshal.GetLastWin32Error()));

        return elevation.TokenIsElevated != 0;
    }

    private static unsafe bool IsSameUser(SafeHandle first, SafeHandle second)
    {
        byte[] firstUser = ReadTokenUser(first);
        byte[] secondUser = ReadTokenUser(second);

        fixed (byte* firstBuffer = firstUser)
        fixed (byte* secondBuffer = secondUser)
        {
            return PInvoke.EqualSid(((TOKEN_USER*)firstBuffer)->User.Sid, ((TOKEN_USER*)secondBuffer)->User.Sid);
        }
    }

    private static unsafe byte[] ReadTokenUser(SafeHandle token)
    {
        PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenUser, null, 0, out uint length);
        byte[] buffer = new byte[length];

        fixed (byte* pointer = buffer)
        {
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenUser, pointer, length, out uint _))
                throw new UserRightsUnavailableException("An account could not be read from its rights.", new Win32Exception(Marshal.GetLastWin32Error()));
        }

        return buffer;
    }

    /// <summary>
    /// Creates a pipe whose child end can be inherited and whose parent end cannot.
    /// </summary>
    private static unsafe void CreateInheritablePipe(out SafeFileHandle parentEnd, out SafeFileHandle childEnd, bool childReads = false)
    {
        SECURITY_ATTRIBUTES attributes = new SECURITY_ATTRIBUTES { nLength = (uint)sizeof(SECURITY_ATTRIBUTES), bInheritHandle = true };

        if (!PInvoke.CreatePipe(out SafeFileHandle readEnd, out SafeFileHandle writeEnd, attributes, PipeBufferSize))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        parentEnd = childReads ? writeEnd : readEnd;
        childEnd = childReads ? readEnd : writeEnd;

        if (!PInvoke.SetHandleInformation(parentEnd, (uint)HANDLE_FLAGS.HANDLE_FLAG_INHERIT, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private static unsafe Process CreateSuspended(SafeFileHandle token, string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string? workingDirectory, SafeFileHandle input, SafeFileHandle output, SafeFileHandle error)
    {
        char[] commandLine = (CommandLine.Build(fileName, arguments) + '\0').ToCharArray();
        string environmentBlock = BuildEnvironmentBlock(environment);
        bool added = false;
        input.DangerousAddRef(ref added);
        output.DangerousAddRef(ref added);
        error.DangerousAddRef(ref added);

        try
        {
            STARTUPINFOW startup = new STARTUPINFOW
            {
                cb = (uint)sizeof(STARTUPINFOW),
                dwFlags = STARTUPINFOW_FLAGS.STARTF_USESTDHANDLES | STARTUPINFOW_FLAGS.STARTF_USESHOWWINDOW,
                wShowWindow = (ushort)HideWindow,
                hStdInput = (HANDLE)input.DangerousGetHandle(),
                hStdOutput = (HANDLE)output.DangerousGetHandle(),
                hStdError = (HANDLE)error.DangerousGetHandle()
            };
            PROCESS_INFORMATION information;

            fixed (char* application = fileName)
            fixed (char* command = commandLine)
            fixed (char* block = environmentBlock)
            fixed (char* folder = workingDirectory)
            {
                uint flags = TokenProcessNativeMethods.CreateSuspended | TokenProcessNativeMethods.CreateUnicodeEnvironment | TokenProcessNativeMethods.CreateNewConsole;

                if (TokenProcessNativeMethods.CreateProcessWithTokenW(token.DangerousGetHandle(), 0, application, command, flags, block, folder, &startup, &information) == 0)
                    throw new UserRightsUnavailableException($"'{Path.GetFileName(fileName)}' could not be started with your own rights.", new Win32Exception(Marshal.GetLastWin32Error()));
            }

            try
            {
                // Holding the process handle keeps its id from being reused while the
                // Process object opens its own handle.
                Process process = Process.GetProcessById((int)information.dwProcessId);
                _ = process.SafeHandle;

                if (PInvoke.ResumeThread(information.hThread) == uint.MaxValue)
                {
                    PInvoke.TerminateProcess(information.hProcess, 1);
                    process.Dispose();
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                return process;
            }
            finally
            {
                PInvoke.CloseHandle(information.hThread);
                PInvoke.CloseHandle(information.hProcess);
            }
        }
        finally
        {
            input.DangerousRelease();
            output.DangerousRelease();
            error.DangerousRelease();
        }
    }

    /// <summary>
    /// This process's environment with the given variables added or replaced, sorted as
    /// Windows expects, in the Unicode block format.
    /// </summary>
    private static string BuildEnvironmentBlock(IReadOnlyDictionary<string, string> environment)
    {
        SortedDictionary<string, string> variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            variables[(string)entry.Key] = (string?)entry.Value ?? string.Empty;
        }

        foreach (KeyValuePair<string, string> variable in environment)
        {
            variables[variable.Key] = variable.Value;
        }

        StringBuilder block = new StringBuilder();

        foreach (KeyValuePair<string, string> variable in variables)
        {
            block.Append(variable.Key).Append('=').Append(variable.Value).Append('\0');
        }

        return block.Append('\0').ToString();
    }
    #endregion
}
