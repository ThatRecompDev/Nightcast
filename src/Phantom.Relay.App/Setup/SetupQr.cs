// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using System.Numerics;
using Phantom.Engine.Core;
using Phantom.Engine.Core.Memory;
using Phantom.Engine.Graphics.Canvas;
using Phantom.Engine.Graphics.Devices;
using Phantom.Engine.Hosting;

namespace Phantom.Relay.App.Setup;

/// <summary>
/// A QR code on the setup screen, in the window's top-right corner: a white square with the quiet zone, each run of
/// dark modules in a row one rectangle, on whole pixels so a phone reads it from across a room or off a handheld.
/// </summary>
public sealed class SetupQr
{
    /// <summary>NOT DATA: the share of the window's height the code takes, quiet zone included.</summary>
    public const float HeightShare = 0.5f;

    /// <summary>NOT DATA: the share of the window's width the code may take at most.</summary>
    public const float WidthShare = 0.4f;

    /// <summary>NOT DATA: the gap to the window's edges, as a share of the height.</summary>
    public const float MarginShare = 0.04f;

    /// <summary>A version-10 code has at most 57 runs a row; six vertices a rectangle, with room for the square.</summary>
    private const int Vertices = 57 * 57 * 6;

    private const int Commands = 4;

    /// <summary>The quiet zone is on both sides.</summary>
    private const int Sides = 2;

    private static readonly Vector4 Light = new(1f, 1f, 1f, 1f);
    private static readonly Vector4 Dark = new(0f, 0f, 0f, 1f);

    private readonly IGraphicsDevice _device;
    private readonly IWindow _window;
    private readonly CanvasBatch _batch = new(Vertices, Commands);
    private CanvasRenderer? _canvas;
    private QrCode? _code;
    private (Vector2 Min, Vector2 Max)[] _runs = [];
    private Vector2 _squareMin;
    private Vector2 _squareMax;

    public SetupQr(IGraphicsDevice device, IWindow window)
    {
        _device = device;
        _window = window;
    }

    /// <summary>The width the code takes off the window's right, margins included; 0 with no code.</summary>
    public int ReservedWidth { get; private set; }

    /// <summary>The side of the code's square for a window of <paramref name="width"/> by <paramref name="height"/>, on whole modules.</summary>
    public static int ModulePixels(QrCode code, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(code);
        int modules = code.Size + (Sides * QrCode.QuietZone);
        float side = Math.Min(height * HeightShare, width * WidthShare);

        return Math.Max(1, (int)(side / modules));
    }

    public void Initialize()
    {
        _canvas = new CanvasRenderer(_device, Vertices, new NativeBlockAllocator());
        _canvas.Initialize();
    }

    /// <summary>Lays out <paramref name="code"/> (null: nothing) for the window as it is now.</summary>
    public void Show(QrCode? code)
    {
        _code = code;

        if (code is null)
        {
            _runs = [];
            ReservedWidth = 0;

            return;
        }

        int module = ModulePixels(code, _window.Width, _window.Height);
        int side = module * (code.Size + (Sides * QrCode.QuietZone));
        int margin = (int)(_window.Height * MarginShare);
        int left = _window.Width - margin - side;
        int top = margin;

        _squareMin = new Vector2(left, top);
        _squareMax = new Vector2(left + side, top + side);
        ReservedWidth = side + (Sides * margin);

        var runs = new List<(Vector2, Vector2)>();
        int originX = left + (module * QrCode.QuietZone);
        int originY = top + (module * QrCode.QuietZone);

        for (var y = 0; y < code.Size; y++)
        {
            for (var x = 0; x < code.Size; x++)
            {
                if (!code.IsDark(x, y))
                {
                    continue;
                }

                int start = x;

                while (x + 1 < code.Size && code.IsDark(x + 1, y))
                {
                    x++;
                }

                runs.Add((new Vector2(originX + (start * module), originY + (y * module)), new Vector2(originX + ((x + 1) * module), originY + ((y + 1) * module))));
            }
        }

        _runs = [.. runs];
    }

    /// <summary>The code over what the open frame pass holds.</summary>
    [HotPath]
    public void Draw()
    {
        if (_canvas is null || _code is null)
        {
            return;
        }

        _batch.Begin(_window.Width, _window.Height);
        _batch.UseBlend(CanvasBlend.SourceOver);
        _batch.Use(CanvasTexture.White, CanvasSampling.Nearest, CanvasFill.Texture);
        _batch.Rectangle(_squareMin, _squareMax, Vector2.Zero, Vector2.One, Light, Vector4.Zero);

        foreach (var (min, max) in _runs)
        {
            _batch.Rectangle(min, max, Vector2.Zero, Vector2.One, Dark, Vector4.Zero);
        }

        _canvas.Draw(_batch);
    }

    public void Cleanup()
    {
        _canvas?.Cleanup();
        _canvas = null;
        _device.DestroyRetired();
    }
}
