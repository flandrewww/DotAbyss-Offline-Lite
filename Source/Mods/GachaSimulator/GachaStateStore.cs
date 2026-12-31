using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx;
using BepInEx.Logging;

namespace DotAbyssGacha;

/// <summary>抽卡独立存档。不会读取或写入 StoryViewer、BattlePractice 的状态。</summary>
public sealed class GachaStateStore
{
    private readonly ManualLogSource _log;
    private readonly object _lock = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private string _loadedJson;
    private bool _loadFailed;
    public string FilePath { get; }

    public GachaStateStore(ManualLogSource log, string filePath = null)
    {
        _log = log;
        FilePath = Path.GetFullPath(filePath ?? Path.Combine(Paths.ConfigPath, "dotabyss.gacha.state.json"));
    }

    public GachaState Load(Func<GachaState> create = null)
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    if (_loadedJson != null || File.Exists(FilePath + ".bak"))
                        throw new InvalidDataException("主存档缺失，请检查抽卡存档及其 .bak 备份。");
                    var fresh = create == null ? new GachaState() : create();
                    _loadFailed = false;
                    Save(fresh);
                    return fresh;
                }

                var json = File.ReadAllText(FilePath);
                var state = Parse(json);
                _loadedJson = json;
                _loadFailed = false;
                return state;
            }
            catch (Exception ex)
            {
                _loadFailed = true;
                _log?.LogError($"抽卡存档读取失败，已禁止覆盖原文件。{FilePath}。{ex.Message}");
                throw;
            }
        }
    }

    // 旧版未写出的字段由 GachaState 初始化。无版本的空对象或未来版本都不能当空档使用。
    private static GachaState Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(nameof(GachaState.SchemaVersion), out _) ||
            !root.TryGetProperty(nameof(GachaState.TotalPulls), out _))
            throw new InvalidDataException("抽卡存档头缺失。");
        var state = root.Deserialize<GachaState>();
        Validate(state);
        return state;
    }

    private static void Validate(GachaState state)
    {
        if (state == null || state.SchemaVersion != 1)
            throw new InvalidDataException("抽卡存档版本不受支持。");
        if (state.TotalPulls < 0 || state.PaidGems < 0 || state.FreeGems < 0 ||
            state.GachaTickets < 0 || state.GachaPoints < 0 || state.AbyssSeals < 0 || state.DuplicatePoints < 0 ||
            state.OtherTickets == null || state.OtherTickets.Any(x => x.Key <= 0 || x.Key == GachaState.PremiumTicketId || x.Value < 0) ||
            state.MileageItems == null || state.MileageItems.Any(x => !GachaMileage.IsInventoryItem(x.Key) || x.Value < 0) ||
            state.OtherPoints == null || state.OtherPoints.Any(x => x.Key <= 0 || x.Key == GachaState.PremiumPointType || x.Value < 0) ||
            state.OfferUses == null || state.OfferUses.Any(x => x.Key <= 0 || x.Value == null || x.Value.Count < 0 || x.Value.Day < 0) ||
            state.ExchangeUses == null || state.ExchangeUses.Any(x => !GachaExchange.ValidUsage(x.Key,x.Value)) ||
            state.PremiumPickupIds == null || state.PremiumPickupIds.Any(string.IsNullOrWhiteSpace) ||
            state.SelectPickupIds == null || state.SelectPickupIds.Any(string.IsNullOrWhiteSpace) ||
            state.CharacterCopies == null || state.CharacterCopies.Values.Any(x => x < 0) ||
            state.ConvertedItems == null || state.ConvertedItems.Values.Any(x => x < 0) ||
            state.PoolPullCounts == null || state.PoolPullCounts.Values.Any(x => x < 0) ||
            state.PoolPityCounters == null || state.PoolPityCounters.Values.Any(x => x < 0) ||
            state.Pools == null || state.Pools.Values.Any(x => x == null ||
                x.PullCount < 0 || x.MileagePoints < 0 || x.PityCounter < 0) ||
            state.History == null || state.History.Any(x => x == null || string.IsNullOrWhiteSpace(x.PoolId) ||
                x.OfferId < 0 || x.PointType < 0 || x.Points < 0 || (x.Count != 1 && x.Count != 10) || x.CharacterIds == null ||
                x.CharacterIds.Count != x.Count || x.CharacterIds.Any(string.IsNullOrWhiteSpace)))
            throw new InvalidDataException("抽卡存档中的余额、卡池进度或历史记录异常。");
    }

    public void Save(GachaState state)
    {
        lock (_lock)
        {
            if (_loadFailed)
                throw new InvalidOperationException("存档读取失败，请修复并重新读取后再保存。");
            Validate(state);
            var json = JsonSerializer.Serialize(state, JsonOptions);
            var backup = FilePath + ".bak";
            var replace = File.Exists(FilePath);
            if (replace)
            {
                var existing = File.ReadAllText(FilePath);
                if (_loadedJson == null) Parse(existing);
                else if (!string.Equals(existing, _loadedJson, StringComparison.Ordinal))
                    throw new IOException("抽卡存档已被外部修改，请重新加载。");
            }
            else if (_loadedJson != null || File.Exists(backup))
                throw new IOException("主存档缺失，已保留备份并停止写入。");

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                    stream.Flush(true);
                }
                if (replace) File.Replace(temp, FilePath, backup);
                else File.Move(temp, FilePath);
                _loadedJson = json;
            }
            catch
            {
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }
    }
}
