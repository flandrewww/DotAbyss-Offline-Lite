using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace DotAbyssGacha;

// 发行版在本机生成索引时固定摘要，与战斗共用同一份主表。
internal static class NativeMaster
{
    internal static byte[] Read(string root, string source = null)
    {
        string local = Path.Combine(root, "LocalData");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(local, "practice-version.json")));
        return ReadChecked(doc.RootElement, name => {
            if (source == null) return File.ReadAllBytes(Path.Combine(local,"DownloadCache",name));
            if (!Path.IsPathFullyQualified(source) || Path.GetFileName(source) != name)
                throw new InvalidDataException("抽卡数据来源与清单不符。");
            return File.ReadAllBytes(source);
        });
    }

    internal static byte[] ReadChecked(JsonElement spec, Func<string,byte[]> read)
    {
        if (spec.GetProperty("version").GetString() != "1.21.0")
            throw new InvalidDataException("原生抽卡需要 1.21.0 本体和主表。");
        string name = spec.GetProperty("master").GetString();
#if LITE_LOCAL_MASTER
        if (name != "master.dat") throw new InvalidDataException("离线主表文件名不匹配。");
        string expected = MasterBinding.Hash;
#else
        string expected = name switch
        {
            "c1b77ce0e529127d8e0702ae14957652.dat" => "2302743a824255760c6082aac59cf26d536d8bcec575311ab8b92c72e8c0916b",
            "e09e6948faf97dadd7376818e2b4f2e6.dat" => "bc53dcadcbb3b92888358becbe0ce3516aca5d9b3554359b0aa4bead93fd90e6",
            "7cf1bed8d37bb94aba1496268651f84c.dat" => "8984a36fcef74f4fe0babe3fe5414a2c82cf04ae9875c959e1e8fa9f8751131f",
            _ => throw new InvalidDataException("尚未验证此版本的抽卡主表。")
        };
#endif
        if (spec.GetProperty("sha256").GetProperty("master").GetString() != expected)
            throw new InvalidDataException("抽卡主表清单不匹配。");
        byte[] data = read(name);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(data)), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("抽卡主表校验失败，请修复离线数据。");
        return data;
    }
}
