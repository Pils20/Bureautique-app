using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BureautiqueApp.LocalAi;

/// <summary>
/// Pseudo-console Windows (ConPTY) : lance un programme console (PowerShell, Claude Code…)
/// sans fenêtre, et nous donne son affichage brut (texte + séquences ANSI) et son clavier.
/// C'est la même technique que Windows Terminal ou VS Code.
/// Le programme et tous ses enfants sont mis dans un « job » Windows :
/// si BlopbLauncher se ferme ou plante, ils sont arrêtés avec lui (aucun processus orphelin).
/// </summary>
public sealed class PseudoConsole : IDisposable
{
    private IntPtr _hpc;
    private IntPtr _hProcess;
    private IntPtr _job;
    private IntPtr _attrList;
    private FileStream? _input;
    private SafeFileHandle? _outRead;
    private readonly BlockingCollection<byte[]> _writes = new();
    private Thread? _reader;
    private int _disposed;
    private readonly object _hpcLock = new();

    public int ProcessId { get; private set; }

    /// <summary>Octets affichés par le programme (appelé sur un thread de fond).</summary>
    public event Action<byte[], int>? Output;

    /// <summary>Le programme s'est terminé (code de sortie). Appelé sur un thread de fond, après la dernière sortie.</summary>
    public event Action<int>? Exited;

    private PseudoConsole() { }

    /// <param name="commandLine">Ligne de commande complète, ex. <c>powershell.exe -NoLogo</c>.</param>
    /// <param name="workingDirectory">Dossier de départ.</param>
    /// <param name="environment">Variables à ajouter / remplacer (valeur null = variable supprimée).</param>
    public static PseudoConsole Start(string commandLine, string workingDirectory,
                                      IDictionary<string, string?> environment, int cols, int rows)
    {
        var pc = new PseudoConsole();
        try
        {
            pc.StartCore(commandLine, workingDirectory, environment, cols, rows);
            return pc;
        }
        catch
        {
            pc.Dispose();
            throw;
        }
    }

    private void StartCore(string commandLine, string cwd, IDictionary<string, string?> env, int cols, int rows)
    {
        // 1. Deux tuyaux : clavier → programme, programme → affichage.
        if (!CreatePipe(out var inRead, out var inWrite, IntPtr.Zero, 0)) throw new Win32Exception();
        if (!CreatePipe(out var outRead, out var outWrite, IntPtr.Zero, 0)) throw new Win32Exception();

        // 2. La pseudo-console elle-même.
        int hr = CreatePseudoConsole(new Coord(Clamp(cols), Clamp(rows)), inRead, outWrite, 0, out _hpc);
        // Les extrémités « côté console » appartiennent maintenant à la pseudo-console : on peut les fermer.
        inRead.Dispose();
        outWrite.Dispose();
        if (hr != 0) throw Marshal.GetExceptionForHR(hr) ?? new Win32Exception(hr);

        _input = new FileStream(inWrite, FileAccess.Write, 1, false);
        _outRead = outRead;

        // 3. Attache la pseudo-console au processus qu'on va créer.
        IntPtr size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        _attrList = Marshal.AllocHGlobal(size);
        if (!InitializeProcThreadAttributeList(_attrList, 1, 0, ref size)) throw new Win32Exception();
        if (!UpdateProcThreadAttribute(_attrList, 0, (IntPtr)ProcThreadAttributePseudoConsole, _hpc,
                                       (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
            throw new Win32Exception();

        var si = new StartupInfoEx();
        si.StartupInfo.cb = Marshal.SizeOf<StartupInfoEx>();
        // Poignées standard vides : sinon le programme pourrait écrire ailleurs que dans notre console.
        si.StartupInfo.dwFlags = StartfUseStdHandles;
        si.lpAttributeList = _attrList;

        IntPtr envBlock = Marshal.StringToHGlobalUni(BuildEnvironmentBlock(env));
        try
        {
            var cmd = new StringBuilder(commandLine); // CreateProcessW veut un tampon modifiable
            string? dir = Directory.Exists(cwd) ? cwd : null;
            if (!CreateProcessW(null, cmd, IntPtr.Zero, IntPtr.Zero, false,
                                ExtendedStartupInfoPresent | CreateUnicodeEnvironment | CreateSuspended,
                                envBlock, dir, ref si, out var pi))
                throw new Win32Exception();

            _hProcess = pi.hProcess;
            ProcessId = pi.dwProcessId;

            // 4. Job « tuer à la fermeture » : le programme ET ses enfants meurent avec nous.
            _job = CreateJobObjectW(IntPtr.Zero, null);
            if (_job != IntPtr.Zero)
            {
                var info = new JobObjectExtendedLimitInformation();
                info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
                SetInformationJobObject(_job, JobObjectExtendedLimitInformationClass, ref info,
                                        Marshal.SizeOf<JobObjectExtendedLimitInformation>());
                AssignProcessToJobObject(_job, _hProcess);
            }
            ResumeThread(pi.hThread);
            CloseHandle(pi.hThread);
        }
        finally
        {
            Marshal.FreeHGlobal(envBlock);
        }

        // 5. Lecture de l'affichage, écriture du clavier, surveillance de la fin.
        _reader = new Thread(ReadLoop) { IsBackground = true, Name = "ConPTY lecture" };
        _reader.Start();
        new Thread(WriteLoop) { IsBackground = true, Name = "ConPTY écriture" }.Start();
        new Thread(WaitLoop) { IsBackground = true, Name = "ConPTY fin" }.Start();
    }

    private void ReadLoop()
    {
        var buffer = new byte[32 * 1024];
        try
        {
            using var stream = new FileStream(_outRead!, FileAccess.Read, 1, false);
            while (true)
            {
                int n = stream.Read(buffer, 0, buffer.Length);
                if (n <= 0) break;
                Output?.Invoke(buffer, n);
            }
        }
        catch
        {
            // Tuyau fermé : la session est finie.
        }
    }

    private void WriteLoop()
    {
        try
        {
            foreach (var data in _writes.GetConsumingEnumerable())
            {
                _input!.Write(data, 0, data.Length);
                _input.Flush();
            }
        }
        catch
        {
            // Programme terminé pendant l'écriture : rien à faire.
        }
    }

    private void WaitLoop()
    {
        WaitForSingleObject(_hProcess, Infinite);
        GetExitCodeProcess(_hProcess, out uint code);

        // Ferme la pseudo-console : elle vide ce qui reste à afficher puis coupe le tuyau → fin de ReadLoop.
        ClosePseudoConsoleOnce();
        _reader?.Join(3000);
        _writes.CompleteAdding();
        Exited?.Invoke(unchecked((int)code));
    }

    private void ClosePseudoConsoleOnce()
    {
        IntPtr h;
        lock (_hpcLock)
        {
            h = _hpc;
            _hpc = IntPtr.Zero;
        }
        if (h != IntPtr.Zero) ClosePseudoConsole(h);
    }

    /// <summary>Envoie du texte comme si on le tapait au clavier.</summary>
    public void Write(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Write(Encoding.UTF8.GetBytes(text));
    }

    public void Write(byte[] data)
    {
        if (_disposed != 0 || _writes.IsAddingCompleted) return;
        try { _writes.Add(data); } catch (InvalidOperationException) { }
    }

    public void Resize(int cols, int rows)
    {
        lock (_hpcLock)
        {
            if (_hpc != IntPtr.Zero) ResizePseudoConsole(_hpc, new Coord(Clamp(cols), Clamp(rows)));
        }
    }

    /// <summary>Arrête le programme et tous ses enfants.</summary>
    public void Kill()
    {
        if (_job != IntPtr.Zero) TerminateJobObject(_job, 1);
        else if (_hProcess != IntPtr.Zero) TerminateProcess(_hProcess, 1);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Kill();
        // La fermeture de la pseudo-console peut attendre la fin de l'affichage : jamais sur le thread de l'interface.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            ClosePseudoConsoleOnce();
            try { _writes.CompleteAdding(); } catch { }
            try { _input?.Dispose(); } catch { }
            if (_job != IntPtr.Zero) { CloseHandle(_job); _job = IntPtr.Zero; }
            if (_attrList != IntPtr.Zero)
            {
                DeleteProcThreadAttributeList(_attrList);
                Marshal.FreeHGlobal(_attrList);
                _attrList = IntPtr.Zero;
            }
        });
    }

    private static short Clamp(int v) => (short)Math.Clamp(v, 2, 1000);

    /// <summary>Bloc d'environnement Windows : variables actuelles + les nôtres, triées, séparées par \0.</summary>
    public static string BuildEnvironmentBlock(IDictionary<string, string?> overrides)
    {
        var env = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry e in Environment.GetEnvironmentVariables())
            if (e.Key is string k && k.Length > 0) env[k] = e.Value as string ?? "";
        foreach (var kv in overrides)
        {
            if (kv.Value == null) env.Remove(kv.Key);
            else env[kv.Key] = kv.Value;
        }
        var sb = new StringBuilder();
        foreach (var kv in env) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        sb.Append('\0');
        return sb.ToString();
    }

    // =====================================================================
    //  Win32
    // =====================================================================

    private const int ProcThreadAttributePseudoConsole = 0x00020016;
    private const int StartfUseStdHandles = 0x00000100;
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint CreateSuspended = 0x00000004;
    private const uint Infinite = 0xFFFFFFFF;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private const int JobObjectExtendedLimitInformationClass = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct Coord
    {
        public short X;
        public short Y;
        public Coord(short x, short y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int cb;
        public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle hReadPipe, out SafeFileHandle hWritePipe, IntPtr lpPipeAttributes, int nSize);

    [DllImport("kernel32.dll")]
    private static extern int CreatePseudoConsole(Coord size, SafeFileHandle hInput, SafeFileHandle hOutput, uint dwFlags, out IntPtr phPC);

    [DllImport("kernel32.dll")]
    private static extern int ResizePseudoConsole(IntPtr hPC, Coord size);

    [DllImport("kernel32.dll")]
    private static extern void ClosePseudoConsole(IntPtr hPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, IntPtr attribute, IntPtr lpValue,
                                                         IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, StringBuilder lpCommandLine, IntPtr lpProcessAttributes,
                                              IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags,
                                              IntPtr lpEnvironment, string? lpCurrentDirectory,
                                              ref StartupInfoEx lpStartupInfo, out ProcessInformation lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, ref JobObjectExtendedLimitInformation info, int cbInfo);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(IntPtr hJob, uint uExitCode);
}
