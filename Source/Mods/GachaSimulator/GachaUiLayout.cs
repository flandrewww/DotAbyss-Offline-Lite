using System;

namespace DotAbyssGacha;

/// <summary>视频截图对应的设计坐标。渲染层按实际窗口等比缩放这些矩形。</summary>
public static class GachaUiLayout
{
    public const float DesignWidth = 1774f;
    public const float DesignHeight = 996f;

    public static readonly GachaRect Header = new(0f, 0f, DesignWidth, 105f);
    public static readonly GachaRect PoolRail = new(38f, 116f, 310f, 485f);
    public static readonly GachaRect MainBanner = new(-137f, -148f, 2048f, 1292f);
    public static readonly GachaRect CurrencyBar = new(1098f, 8f, 655f, 72f);
    public static readonly GachaRect ExchangeButton = new(40f, 620f, 300f, 66f);
    public static readonly GachaRect PickupPanel = new(42f, 775f, 335f, 181f);
    public static readonly GachaRect SinglePullButton = new(985f, 855f, 245f, 98f);
    public static readonly GachaRect TicketPullButton = new(1250f, 855f, 245f, 98f);
    public static readonly GachaRect TenPullButton = new(1514f, 855f, 245f, 98f);
    public static readonly GachaRect ConfirmDialog = new(335f, 130f, 1110f, 735f);
    public static readonly GachaRect ResultCards = new(10f, 105f, 1754f, 565f);

    public static GachaRect ScaleTo(float width, float height, GachaRect designRect)
    {
        var scale = Math.Min(width / DesignWidth, height / DesignHeight);
        var offsetX = (width - DesignWidth * scale) * 0.5f;
        var offsetY = (height - DesignHeight * scale) * 0.5f;
        return new GachaRect(offsetX + designRect.X * scale, offsetY + designRect.Y * scale,
            designRect.Width * scale, designRect.Height * scale);
    }
}

public readonly struct GachaRect
{
    public GachaRect(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public float X { get; }
    public float Y { get; }
    public float Width { get; }
    public float Height { get; }
    public bool Contains(float x, float y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
    public GachaRect Inset(float n) => new(X+n, Y+n, Width-2*n, Height-2*n);
}
