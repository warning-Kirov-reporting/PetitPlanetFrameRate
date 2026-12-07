using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PetitPlanetFrameRate;

internal sealed class FrameLimitSession : IDisposable
{
    private const uint Access = 0x00100000 | 0x0400 | 0x0010 | 0x0020 | 0x0008;
    private static ReadOnlySpan<byte> LimiterAnchor => [0x0F, 0x5B, 0xC9, 0xF3, 0x0F, 0x59, 0x0D];
    private SafeProcessHandle? handle;
    private nint address;
    private int original;
    internal int? Applied { get; private set; }
    internal string? DetectedGamePath { get; private set; }
    private const string AccessDenied = "检测到游戏，但当前权限无法访问。帧率未修改。";

    internal const int Minimum = 60;
    internal const int Maximum = 360;
    internal const int Unlimited = -1;

    internal (string Message, bool Waiting) Apply(int target, string? selectedGamePath)
    {
        if (target != Unlimited && target is < Minimum or > Maximum) throw new ArgumentOutOfRangeException(nameof(target));
        try
        {
            if (handle is not null && HasExited()) DropHandle();
            if (handle is null && Attach(selectedGamePath) is { } waiting) return (waiting, true);
            int before = ReadInt(address);
            if (Applied is int previous && before != previous && before != original)
                return ("游戏已更改目标帧率。", false);

            if (before != target) WriteInt(target);
            Applied = target;
            if (ReadInt(address) != target) return ("游戏未保留该设置。", false);
            return ($"已应用 · {(target == Unlimited ? "无上限" : $"{target} 帧")}", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or BadImageFormatException or InvalidOperationException)
        {
            if (!Applied.HasValue) DropHandle();
            if (error is Win32Exception { NativeErrorCode: 5 } or UnauthorizedAccessException)
                return (AccessDenied, !Applied.HasValue);
            return (error.Message, false);
        }
    }

    internal string? Observe()
    {
        if (handle is null || Applied is not int value) return null;
        if (HasExited())
        {
            DropHandle();
            return "游戏已退出。";
        }
        try { return ReadInt(address) == value ? null : "游戏已更改目标帧率，可调整档位重新应用。"; }
        catch (Win32Exception) { return "暂时无法核对游戏中的目标帧率。"; }
    }

    internal string Restore()
    {
        if (handle is null || Applied is not int previous) return "已恢复游戏默认设置。";
        try
        {
            if (HasExited()) return "游戏已退出。";
            int current = ReadInt(address);
            if (current != original)
            {
                if (current != previous) return "游戏已更改帧率，保留当前游戏设置。";
                WriteInt(original);
                if (ReadInt(address) != original) return "游戏未保留恢复的设置。";
            }
            return "已恢复游戏原有设置。";
        }
        catch (Win32Exception) { return "恢复未确认，请重启游戏恢复其默认设置。"; }
        finally { DropHandle(); }
    }

    internal static bool IsGameExecutable(string path) =>
        Path.GetFileName(path).Equals("PetitPlanet.exe", StringComparison.OrdinalIgnoreCase) &&
        File.Exists(path) && File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "UnityPlayer.dll"));

    private string? Attach(string? selectedGamePath)
    {
        DetectedGamePath = null;
        var games = Process.GetProcessesByName("PetitPlanet");
        try
        {
            if (games.Length == 0)
            {
                if (FindWindow(null, "星布谷地") != 0 || FindWindow(null, "Petit Planet") != 0)
                    return AccessDenied;
                return selectedGamePath is null ? "已开启，等待星布谷地启动。" : "已开启，等待所选游戏启动。";
            }
            if (games.Length > 1) return "检测到多个游戏进程，请只保留一个。";

            var game = games[0];
            string gamePath = game.MainModule?.FileName ?? throw new IOException("暂时无法确认游戏程序的位置。");
            if (!Path.GetFileName(gamePath).Equals("PetitPlanet.exe", StringComparison.OrdinalIgnoreCase))
                throw new IOException("无法确认游戏程序身份。");
            DetectedGamePath = gamePath;
            if (selectedGamePath is not null && !gamePath.Equals(selectedGamePath, StringComparison.OrdinalIgnoreCase))
                return "正在运行的是另一份游戏，请启动所选路径的游戏本体。";
            string unityPath = Path.Combine(Path.GetDirectoryName(gamePath)!, "UnityPlayer.dll");
            ProcessModule? unity = game.Modules.Cast<ProcessModule>().SingleOrDefault(module =>
                module.FileName.Equals(unityPath, StringComparison.OrdinalIgnoreCase));
            if (unity is null) return "游戏正在启动，准备应用帧率。";

            handle = OpenProcess(Access, false, game.Id);
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            using var stream = File.OpenRead(unityPath);
            using var pe = new PEReader(stream);
            var headers = pe.PEHeaders;
            if (headers.CoffHeader.Machine != Machine.Amd64) throw new IOException("当前游戏版本不受支持。");
            var text = headers.SectionHeaders.FirstOrDefault(section => section.Name == ".text" &&
                section.SectionCharacteristics.HasFlag(SectionCharacteristics.MemExecute));
            if (text.VirtualSize is <= 0 or > 96 * 1024 * 1024 ||
                text.VirtualAddress < 0 || (long)text.VirtualAddress + text.VirtualSize > unity.ModuleMemorySize)
                throw new IOException("无法核对当前游戏版本的限帧位置。");

            nint module = unity.BaseAddress;
            byte[] code = new byte[text.VirtualSize];
            if (!ReadProcessMemory(handle, module + text.VirtualAddress, code, (nuint)code.Length, out nuint bytes) || bytes != (nuint)code.Length)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            int location = LocateLimiter(code, text.VirtualAddress, rva =>
                rva % sizeof(int) == 0 && rva >= 0 && (long)rva + sizeof(int) <= unity.ModuleMemorySize &&
                headers.SectionHeaders.Any(section => section.SectionCharacteristics.HasFlag(SectionCharacteristics.MemWrite) &&
                    !section.SectionCharacteristics.HasFlag(SectionCharacteristics.MemExecute) && rva >= section.VirtualAddress &&
                    (long)rva + sizeof(int) <= (long)section.VirtualAddress + section.VirtualSize));
            if (location < 0) throw new IOException("当前游戏版本的限帧位置无法唯一确认。");
            address = module + location;
            original = ReadInt(address);
            if (original is not (-1 or 0 or 30 or 45 or 60 or 75 or 90 or 120 or 144 or 165 or 180 or 240 or 360 or 1000))
                throw new IOException("限帧初始值异常，已停止写入。");
            return null;
        }
        finally
        {
            foreach (var game in games) game.Dispose();
        }
    }

    internal static int LocateLimiter(ReadOnlySpan<byte> code, int sectionRva, Func<int, bool> isWritableData)
    {
        int found = -1;
        for (int offset = 0; offset < code.Length;)
        {
            int match = code[offset..].IndexOf(LimiterAnchor);
            if (match < 0) break;
            int anchor = offset + match;
            offset = anchor + 1;
            if (anchor < 6 || anchor + 11 > code.Length || code[anchor - 6] != 0x8B || code[anchor - 5] != 0x05)
                continue;
            int displacement = BinaryPrimitives.ReadInt32LittleEndian(code.Slice(anchor - 4, 4));
            long rva = (long)sectionRva + anchor + displacement;
            if (rva < 0 || rva > int.MaxValue || !isWritableData((int)rva)) continue;
            if (found != -1 && found != rva) return -1;
            found = (int)rva;
        }
        return found;
    }

    private int ReadInt(nint target)
    {
        byte[] data = new byte[sizeof(int)];
        if (!ReadProcessMemory(handle!, target, data, sizeof(int), out nuint bytes) || bytes != sizeof(int))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return BinaryPrimitives.ReadInt32LittleEndian(data);
    }

    private void WriteInt(int value)
    {
        byte[] data = BitConverter.GetBytes(value);
        if (!WriteProcessMemory(handle!, address, data, sizeof(int), out nuint bytes) || bytes != sizeof(int))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private bool HasExited() => WaitForSingleObject(handle!, 0) == 0;

    private void DropHandle()
    {
        handle?.Dispose();
        handle = null;
        Applied = null;
        address = 0;
        DetectedGamePath = null;
    }

    public void Dispose() => DropHandle();

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string? className, string title);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(SafeProcessHandle process, nint address, [Out] byte[] bytes, nuint size, out nuint read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(SafeProcessHandle process, nint address, byte[] bytes, nuint size, out nuint written);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);
}
