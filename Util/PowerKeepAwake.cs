using System.Runtime.InteropServices;

namespace NtfsRescue.Util;

/// <summary>
/// Drží systém zobudený a obrazovku zapnutú počas dlhého testu povrchu, aby
/// Windows nezastavil čítanie pri vypnutí obrazovky. Po testu sa stav obnoví.
/// </summary>
public static class PowerKeepAwake
{
    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;

    private static readonly object Gate = new();
    private static int _count;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint flags);

    public static void Acquire()
    {
        lock (Gate)
        {
            if (_count++ != 0) return;
            uint flags = EsContinuous | EsSystemRequired | EsDisplayRequired;
            if (SetThreadExecutionState(flags) == 0)
                SetThreadExecutionState(EsContinuous | EsSystemRequired);
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            if (_count == 0) return;
            if (--_count != 0) return;
            SetThreadExecutionState(EsContinuous);
        }
    }

    public static void ReleaseAll()
    {
        lock (Gate)
        {
            _count = 0;
            SetThreadExecutionState(EsContinuous);
        }
    }
}
