using System.Drawing.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using MapFlags = Vortice.Direct3D11.MapFlags;

namespace World;

internal sealed class DepthMap : IDisposable
{
    public readonly ID3D11DepthStencilView Target;
    public readonly ID3D11ShaderResourceView View;

    public DepthMap(ID3D11Device device, uint width, uint height)
    {
        using var tex = device.CreateTexture2D(new Texture2DDescription(Format.R32_Typeless, width, height,
            1, 1, BindFlags.DepthStencil | BindFlags.ShaderResource));
        Target = device.CreateDepthStencilView(tex,
            new DepthStencilViewDescription(DepthStencilViewDimension.Texture2D, Format.D32_Float));
        View = device.CreateShaderResourceView(tex,
            new ShaderResourceViewDescription(ShaderResourceViewDimension.Texture2D, Format.R32_Float, 0, 1));
    }

    public void Dispose()
    {
        Target.Dispose();
        View.Dispose();
    }
}

internal sealed class Targets : IDisposable
{
    public const Format OutputFormat = Format.B8G8R8A8_UNorm;
    public readonly int Width, Height;
    public readonly DepthMap Depth;
    public readonly ID3D11RenderTargetView Color, Final;
    public readonly ID3D11ShaderResourceView ColorView;
    public readonly ID3D11Texture2D Output;
    private readonly ID3D11Texture2D staging;

    public Targets(ID3D11Device device, int width, int height)
    {
        Width = width;
        Height = height;
        uint w = (uint)width, h = (uint)height;
        Depth = new(device, w, h);
        using var color = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, w, h,
            1, 1, BindFlags.RenderTarget | BindFlags.ShaderResource));
        Color = device.CreateRenderTargetView(color);
        ColorView = device.CreateShaderResourceView(color);
        Output = device.CreateTexture2D(new Texture2DDescription(OutputFormat, w, h, 1, 1, BindFlags.RenderTarget));
        Final = device.CreateRenderTargetView(Output);
        staging = device.CreateTexture2D(new Texture2DDescription(OutputFormat, w, h, 1, 1, BindFlags.None,
            ResourceUsage.Staging, CpuAccessFlags.Read));
    }

    public Bitmap Read(ID3D11DeviceContext context)
    {
        context.CopyResource(staging, Output);
        var map = context.Map(staging, 0, MapMode.Read, MapFlags.None);
        try
        {
            using var source = new Bitmap(Width, Height, (int)map.RowPitch, PixelFormat.Format32bppArgb, map.DataPointer);
            return source.Clone(new Rectangle(0, 0, Width, Height), PixelFormat.Format32bppArgb);
        }
        finally { context.Unmap(staging, 0); }
    }

    public float[] DepthSamples(Renderer renderer)
    {
        using var stagingDepth = renderer.Device.CreateTexture2D(new Texture2DDescription(Format.R32_Typeless,
            (uint)Width, (uint)Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        using var resource = Depth.View.Resource;
        var context = renderer.Context;
        context.CopyResource(stagingDepth, resource);
        var map = context.Map(stagingDepth, 0, MapMode.Read, MapFlags.None);
        try
        {
            List<float> values = [];
            for (int y = 3; y <= 5; y++)
            for (int x = 3; x <= 5; x++)
            {
                int offset = (Height * y / 8) * (int)map.RowPitch + (Width * x / 8) * 4;
                int bits = System.Runtime.InteropServices.Marshal.ReadInt32(map.DataPointer, offset);
                float z = BitConverter.Int32BitsToSingle(bits);
                values.Add(.06f * 500 / (500 - z * (500 - .06f)));
            }
            return values.ToArray();
        }
        finally { context.Unmap(stagingDepth, 0); }
    }

    public void Dispose()
    {
        Depth.Dispose();
        Color.Dispose();
        ColorView.Dispose();
        Final.Dispose();
        Output.Dispose();
        staging.Dispose();
    }
}
