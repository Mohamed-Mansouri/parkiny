using QRCoder;
using Parkiny.Shared.Bookings;

namespace Parkiny.Api.Modules.Bookings.Qr;

/// <summary>
/// The QR code of a booking as SVG (004 FR-014; research.md R2; D3): QRCoder (MIT) on the server, holding
/// <c>PARKINY:&lt;code&gt;</c> only, never the booking id. Medium error correction, a quiet zone, black on
/// white so any phone or camera reads it.
/// </summary>
public static class QrImage
{
    public const string ContentType = "image/svg+xml";

    public static string Svg(string code)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(CheckInCode.QrText(code), QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(8);
    }
}
