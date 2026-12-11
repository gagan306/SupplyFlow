using System.Text;
using QRCoder;
using SupplyFlow.Modules.Barcode.Domain;
using ZXing;

namespace SupplyFlow.Modules.Barcode.Generation;

// Renders scannable QR / Code128 symbols without any platform graphics dependency.
// QR comes from QRCoder; Code128 is encoded by ZXing and drawn as SVG rectangles.
public sealed class BarcodeImageGenerator
{
    public string RenderSvg(string content, BarcodeSymbology symbology, int scale = 8)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ArgumentException("Barcode content is required.", nameof(content));
        }

        return symbology == BarcodeSymbology.QR
            ? RenderQrSvg(content, scale)
            : RenderCode128Svg(content, scale);
    }

    public byte[] RenderPng(string content, BarcodeSymbology symbology, int scale = 10)
    {
        if (symbology != BarcodeSymbology.QR)
        {
            throw new InvalidOperationException("PNG output is available for QR codes only; use SVG for Code128.");
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(scale);
    }

    private static string RenderQrSvg(string content, int scale)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(scale);
    }

    private static string RenderCode128Svg(string content, int scale)
    {
        const int barHeight = 12;
        var writer = new MultiFormatWriter();
        var estimatedModules = 11 * (content.Length + 3) + 13;
        var matrix = writer.encode(content, BarcodeFormat.CODE_128, estimatedModules * scale, barHeight * scale);

        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" ")
          .Append($"width=\"{matrix.Width}\" height=\"{matrix.Height}\" viewBox=\"0 0 {matrix.Width} {matrix.Height}\">");
        sb.Append("<rect width=\"100%\" height=\"100%\" fill=\"#ffffff\"/>");

        for (var y = 0; y < matrix.Height; y++)
        {
            var x = 0;
            while (x < matrix.Width)
            {
                if (!matrix[x, y])
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < matrix.Width && matrix[x, y])
                {
                    x++;
                }
                sb.Append($"<rect x=\"{start}\" y=\"{y}\" width=\"{x - start}\" height=\"1\" fill=\"#000000\"/>");
            }
        }

        sb.Append("</svg>");
        return sb.ToString();
    }
}
