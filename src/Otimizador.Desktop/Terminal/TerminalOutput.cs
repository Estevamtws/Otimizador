using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using Otimizador.Application.Optimization;
using Otimizador.Desktop.Common;

namespace Otimizador.Desktop.Terminal;

public sealed record TerminalLine(OutputKind Kind, string Text, DateTime Time)
{
    public override string ToString() => Text;
}

/// <summary>Saída única para comandos e otimizações. Agrupa linhas para não sobrecarregar a interface.</summary>
public sealed class TerminalOutput(IUiDispatcher dispatcher) : IOperationOutput
{
    public const int MaximumLines = 2000;

    private readonly ConcurrentQueue<TerminalLine> _pending = new();
    private int _scheduled;

    public ObservableCollection<TerminalLine> Lines { get; } = [];

    public void Write(OutputKind kind, string text)
    {
        _pending.Enqueue(new TerminalLine(kind, text, DateTime.Now));
        if (Interlocked.Exchange(ref _scheduled, 1) == 0)
        {
            dispatcher.Post(Flush);
        }
    }

    private void Flush()
    {
        Interlocked.Exchange(ref _scheduled, 0);
        while (_pending.TryDequeue(out var line))
        {
            Lines.Add(line);
        }

        while (Lines.Count > MaximumLines)
        {
            Lines.RemoveAt(0);
        }
    }
}
