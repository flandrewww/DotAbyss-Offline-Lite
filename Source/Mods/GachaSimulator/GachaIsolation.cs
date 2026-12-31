using System;
using System.IO;

namespace DotAbyssGacha;

internal static class GachaIsolation
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    internal static bool IsConflict(string name) =>
        Names.Equals(name, "StoryViewer") || Names.Equals(name, "BattlePractice") || Names.Equals(name, "MosaicTest");

    internal static DirectoryInfo CheckIdentity(string marker, string gameRoot, string executable)
    {
        var client = new DirectoryInfo(gameRoot);
        RequirePath(marker, client.FullName);
        RequirePath(executable, Path.Combine(client.FullName, "ドットアビスX.exe"));
        var session = Environment.GetEnvironmentVariable("DOTABYSS_LITE_SESSION");
        if (session != null)
        {
            var flag = new FileInfo(Path.Combine(client.FullName, "BepInEx", "lite-session.txt"));
            RejectLink(new DirectoryInfo(flag.DirectoryName));
            RejectLink(flag);
            if (!Guid.TryParseExact(session, "N", out _) || File.ReadAllText(flag.FullName) != "gacha:"+session)
                throw new InvalidOperationException("管理器的本次抽卡会话不匹配。");
        }
        else if (!Names.Equals(client.Name, "Client") || (!Names.Equals(client.Parent?.Name, "DotAbyssGacha") &&
            !Names.Equals(client.Parent?.Name, "DotAbyssGachaline2")))
            throw new InvalidOperationException("仅允许在独立抽卡副本或管理器校验的目录中启用。");
        foreach (var path in new[] { client.Parent.FullName, client.FullName, executable })
            RejectLink(new FileInfo(path));
        return client;
    }

    internal static void CheckClient(DirectoryInfo client, string plugins, string config, string data)
    {
        RequirePath(data, Path.Combine(client.FullName, "ドットアビスX_Data"));
        var bep = Path.Combine(client.FullName, "BepInEx");
        RequirePath(plugins, Path.Combine(bep, "plugins"));
        RequirePath(config, Path.Combine(bep, "config"));

        foreach (var path in new[] { data, bep, plugins, config })
            RejectLink(new FileInfo(path));
        foreach (var file in new DirectoryInfo(config).EnumerateFileSystemInfos("dotabyss.gacha.*"))
            RejectLink(file);

        string expected = Path.Combine(plugins, "GachaSimulator", "GachaSimulator.dll");
        if (!File.Exists(expected)) throw new FileNotFoundException("未找到独立抽卡插件。", expected);
        CheckPluginDirectory(new DirectoryInfo(plugins), expected);
    }

    private static void RequirePath(string actual, string expected)
    {
        if (string.IsNullOrWhiteSpace(actual) || !Path.IsPathFullyQualified(actual) ||
            !Names.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(actual)), Path.GetFullPath(expected)))
            throw new InvalidOperationException($"抽卡启动标记或 X 客户端路径不匹配。预期 {expected}");
    }

    private static void RejectLink(FileSystemInfo entry)
    {
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"抽卡专用目录中不使用链接。{entry.FullName}");
    }

    private static void CheckPluginDirectory(DirectoryInfo directory, string expected)
    {
        // Inspect before descending so a linked directory cannot escape into another client.
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            RejectLink(entry);
            if (entry is DirectoryInfo child) CheckPluginDirectory(child, expected);
            else if (Names.Equals(entry.Extension, ".dll") && !Names.Equals(entry.FullName, expected))
                throw new InvalidOperationException($"抽卡副本中仍有其他插件 {entry.Name}，请使用 launch-gacha-only.ps1。");
        }
    }
}
