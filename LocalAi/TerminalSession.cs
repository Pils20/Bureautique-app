using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BureautiqueApp.LocalAi;

/// <summary>
/// Une session de terminal (un onglet) : PowerShell ou Claude Code.
/// Les sessions vivent indépendamment de la fenêtre : tu peux fermer BlopbLauncher (il reste près de l'horloge),
/// Claude Code continue de tourner, et quand tu rouvres, l'écran est restauré.
/// </summary>
public sealed class TerminalSession : IDisposable
{
    private static readonly List<TerminalSession> s_all = new();
    private static int s_nextId;

    /// <summary>Toutes les sessions ouvertes (copie).</summary>
    public static IReadOnlyList<TerminalSession> All
    {
        get { lock (s_all) return s_all.ToList(); }
    }

    /// <summary>Une session a été ajoutée, fermée ou s'est terminée (thread quelconque).</summary>
    public static event Action? ListChanged;

    // Ce qui a été affiché, pour restaurer l'écran quand la fenêtre est recréée (2 millions de caractères max).
    private const int ReplayLimit = 2_000_000;
    private readonly LinkedList<string> _replay = new();
    private int _replayLength;
    private readonly object _lock = new();
    private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();
    private char[] _chars = new char[64 * 1024];
    private Action<TerminalSession, string>? _listener;
    private readonly PseudoConsole _console;

    public int Id { get; }
    public string Title { get; set; }
    public bool IsClaude { get; }
    public string WorkingDirectory { get; }
    public string CommandLine { get; }
    public IDictionary<string, string?> Environment { get; }
    public bool HasExited { get; private set; }
    public int? ExitCode { get; private set; }

    /// <summary>Fin du programme (thread de fond).</summary>
    public event Action<TerminalSession>? Exited;

    private TerminalSession(string title, bool isClaude, string commandLine, string cwd,
                            IDictionary<string, string?> env, int cols, int rows)
    {
        Id = System.Threading.Interlocked.Increment(ref s_nextId);
        Title = title;
        IsClaude = isClaude;
        CommandLine = commandLine;
        WorkingDirectory = cwd;
        Environment = env;
        _console = PseudoConsole.Start(commandLine, cwd, env, cols, rows);
        _console.Output += OnOutput;
        _console.Exited += OnExited;
    }

    public static TerminalSession Start(string title, bool isClaude, string commandLine, string cwd,
                                        IDictionary<string, string?> env, int cols, int rows)
    {
        var s = new TerminalSession(title, isClaude, commandLine, cwd, env, cols, rows);
        lock (s_all) s_all.Add(s);
        ListChanged?.Invoke();
        return s;
    }

    private void OnOutput(byte[] data, int count)
    {
        lock (_lock)
        {
            if (_chars.Length < count + 8) _chars = new char[count + 8];
            int n = _decoder.GetChars(data, 0, count, _chars, 0, false); // garde les caractères coupés en deux
            if (n == 0) return;
            string text = new(_chars, 0, n);

            _replay.AddLast(text);
            _replayLength += text.Length;
            while (_replayLength > ReplayLimit && _replay.Count > 1)
            {
                _replayLength -= _replay.First!.Value.Length;
                _replay.RemoveFirst();
            }
            _listener?.Invoke(this, text);
        }
    }

    private void OnExited(int code)
    {
        HasExited = true;
        ExitCode = code;
        Exited?.Invoke(this);
        ListChanged?.Invoke();
    }

    /// <summary>
    /// Branche l'affichage : renvoie tout ce qui a déjà été affiché, puis appelle <paramref name="listener"/>
    /// pour chaque nouveau morceau (sans trou ni doublon entre les deux).
    /// </summary>
    public string Attach(Action<TerminalSession, string> listener)
    {
        lock (_lock)
        {
            _listener = listener;
            var sb = new StringBuilder(_replayLength);
            foreach (var part in _replay) sb.Append(part);
            return sb.ToString();
        }
    }

    public void Detach()
    {
        lock (_lock) _listener = null;
    }

    public void Write(string text) => _console.Write(text);

    /// <summary>Données « binaires » de xterm (rapports souris anciens) : un caractère = un octet.</summary>
    public void WriteBinary(string latin1) => _console.Write(Encoding.Latin1.GetBytes(latin1));

    public void Resize(int cols, int rows) => _console.Resize(cols, rows);

    /// <summary>Ferme l'onglet : arrête le programme et ses enfants.</summary>
    public void Dispose()
    {
        Detach();
        _console.Dispose();
        lock (s_all) s_all.Remove(this);
        ListChanged?.Invoke();
    }
}
