namespace OpenTribes.Benchmarks;

using OpenTribes.Platform.Gfx;

/// <summary>A graphics device that draws nothing and hands out empty textures, so the CPU work of the renderers runs without a GL context.</summary>
internal sealed class NullDevice : IGfxDevice
{
    private sealed class NullTexture : IGfxTexture
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public void Dispose() { }
    }

    /// <summary>The number of 3D draw calls received.</summary>
    public int Draws { get; private set; }
    /// <summary>The number of text draws received.</summary>
    public int Texts { get; private set; }

    public int Width => 640;
    public int Height => 480;
    public void Dispose() { }
    public void SetPalette(PaletteBank bank, float gamma = 1f) { }
    public void FlushTextureCache() { }
    public void FlushTexture(PbmpBitmap bitmap) { }
    public void BeginFrame() { }
    public void EndFrame() { }
    public void Clear(int colorIndex) { }
    public void ClearRgb(byte r, byte g, byte b) { }
    public void SetClip(GfxRect? clip) { }
    public void DrawLine(int x0, int y0, int x1, int y1, int colorIndex) { }
    public void DrawRectOutline(GfxRect rect, int colorIndex) { }
    public void FillRect(GfxRect rect, int colorIndex, float alpha = 1f) { }
    public int DrawText(PftFont font, int x, int y, string text)
    {
        ++Texts;
        return y;
    }
    public void Blit(PbmpBitmap bitmap, int x, int y, BlitFlip flip = BlitFlip.None) { }
    public void BlitRegion(PbmpBitmap bitmap, GfxRect source, int x, int y, BlitFlip flip = BlitFlip.None) { }
    public void BlitStretch(PbmpBitmap bitmap, int x, int y, int width, int height, BlitFlip flip = BlitFlip.None) { }
    public void BlitRegionStretch(PbmpBitmap bitmap, GfxRect source, int x, int y, int width, int height, BlitFlip flip = BlitFlip.None) { }
    public byte[] ReadPixels() => [];
    public IGfxTexture CreateTexture3D(ReadOnlySpan<byte> rgba, int width, int height, TextureOptions options) => new NullTexture { Width = width, Height = height };
    public void BeginScene3D(in Camera3D camera, float hazeR, float hazeG, float hazeB) { }
    public void SetCamera3D(in Camera3D camera) { }
    public void Draw3D(ReadOnlySpan<Vertex3D> triangles, in DrawState3D state) => ++Draws;
    public void EndScene3D() { }
}
