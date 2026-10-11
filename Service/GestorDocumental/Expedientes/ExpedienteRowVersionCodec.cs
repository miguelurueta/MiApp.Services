using System.Buffers.Binary;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public static class ExpedienteRowVersionCodec
{
    public static string Encode(DateTime value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value.Ticks);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static bool TryDecode(string? token, out DateTime value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(token)) return false;
        var normalized = token.Trim();
        if (normalized.Length != 11 || normalized.Any(x => !(char.IsLetterOrDigit(x) || x is '-' or '_')))
            return false;
        try
        {
            var base64 = normalized.Replace('-', '+').Replace('_', '/') + "=";
            var bytes = Convert.FromBase64String(base64);
            if (bytes.Length != sizeof(long)) return false;
            var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes);
            if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) return false;
            value = new DateTime(ticks, DateTimeKind.Unspecified);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
