using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryStats.Core;

public sealed record SoftwareLink(string Name, string Url);

public sealed record Brand(string Id, string Name, IReadOnlyList<SoftwareLink> Software);

public enum BrandCategory { Unknown, Known, Generic }

public sealed record BrandMatch(BrandCategory Category, Brand? Brand, string Reason, string? ChipVendor = null)
{
    public static readonly BrandMatch Unknown = new(BrandCategory.Unknown, null, "Sin coincidencias");
}

/// <summary>Catálogo de marcas cargado desde brands.json (recurso incrustado o archivo).</summary>
public sealed class BrandCatalog
{
    private readonly Dictionary<ushort, Brand> _byUsbVid = new();
    private readonly Dictionary<ushort, Brand> _byBtCompany = new();
    private readonly List<(string Pattern, Brand Brand)> _namePatterns = new();
    private readonly Dictionary<ushort, string> _chipVendors = new();
    private readonly Dictionary<ushort, string> _btChipVendors = new();

    public IReadOnlyList<Brand> Brands { get; }

    private BrandCatalog(CatalogDto dto)
    {
        var brands = new List<Brand>();
        foreach (var b in dto.Brands)
        {
            var brand = new Brand(b.Id, b.Name, b.Software.Select(s => new SoftwareLink(s.Name, s.Url)).ToList());
            brands.Add(brand);
            foreach (var v in b.UsbVids) _byUsbVid[ParseHex(v)] = brand;
            foreach (var c in b.BtCompanyIds) _byBtCompany[ParseHex(c)] = brand;
            foreach (var p in b.NamePatterns) _namePatterns.Add((p.ToLowerInvariant(), brand));
        }
        // Patrones más largos primero: "galaxy buds" antes que "buds", etc.
        _namePatterns.Sort((a, b) => b.Pattern.Length.CompareTo(a.Pattern.Length));
        foreach (var c in dto.ChipVendors) _chipVendors[ParseHex(c.Vid)] = c.Name;
        foreach (var c in dto.BtChipVendors ?? []) _btChipVendors[ParseHex(c.Vid)] = c.Name;
        Brands = brands;
    }

    public static BrandCatalog LoadEmbedded()
    {
        using var s = typeof(BrandCatalog).Assembly.GetManifestResourceStream("BatteryStats.Core.brands.json")
            ?? throw new InvalidOperationException("brands.json no está incrustado");
        return Load(s);
    }

    public static BrandCatalog Load(Stream json)
    {
        // Serializador generado en compilación (no por reflexión): compatible con la publicación recortada.
        var dto = JsonSerializer.Deserialize(json, CoreJsonContext.Default.CatalogDto)
                  ?? throw new InvalidDataException("brands.json vacío");
        return new BrandCatalog(dto);
    }

    public Brand? FindByUsbVid(ushort vid) => _byUsbVid.GetValueOrDefault(vid);
    public Brand? FindByBtCompany(ushort id) => _byBtCompany.GetValueOrDefault(id);
    public string? FindChipVendor(ushort vid) => _chipVendors.GetValueOrDefault(vid);
    public string? FindBtChipVendor(ushort companyId) => _btChipVendors.GetValueOrDefault(companyId);

    public Brand? FindByName(params string?[] texts)
    {
        foreach (var t in texts)
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            var lower = t.ToLowerInvariant();
            foreach (var (pattern, brand) in _namePatterns)
                if (lower.Contains(pattern)) return brand;
        }
        return null;
    }

    private static ushort ParseHex(string s) => ushort.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

}

// Forma de brands.json. Internos (no privados) para que el generador de System.Text.Json pueda verlos.
internal sealed record CatalogDto(
    [property: JsonPropertyName("brands")] List<BrandDto> Brands,
    [property: JsonPropertyName("chipVendors")] List<ChipDto> ChipVendors,
    [property: JsonPropertyName("btChipVendors")] List<ChipDto>? BtChipVendors);

internal sealed record BrandDto(string Id, string Name, List<string> UsbVids, List<string> BtCompanyIds,
    List<string> NamePatterns, List<SoftwareDto> Software);

internal sealed record SoftwareDto(string Name, string Url);

internal sealed record ChipDto(string Vid, string Name);

/// <summary>
/// Serializador JSON generado en compilación. Al publicar recortado (PublishTrimmed) .NET desactiva el JSON por
/// reflexión, y cargar brands.json con él cerraba la app al arrancar.
/// </summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(CatalogDto))]
internal sealed partial class CoreJsonContext : JsonSerializerContext;

/// <summary>
/// Decide si un dispositivo es de marca conocida o genérico. Orden de confianza:
/// 1) VID USB de marca  2) Company ID de Bluetooth SIG  3) nombre/fabricante  4) VID de fabricante de chips → genérico.
/// Excepción: si el nombre indica OTRA marca, gana el nombre. Muchos periféricos baratos copian el VID de
/// Logitech (p. ej. el teclado BLE "SADES K2" se presenta como 046D:B35A) para que el sistema los acepte.
/// </summary>
public sealed class BrandClassifier(BrandCatalog catalog)
{
    public BrandMatch Classify(DeviceSnapshot d)
    {
        var byName = catalog.FindByName(d.Name, d.Manufacturer);

        if (d.VendorId is { } vid)
        {
            var (byId, how) = d.VendorIdSource switch
            {
                VendorIdSource.BluetoothSig => (catalog.FindByBtCompany(vid), $"Bluetooth SIG company ID {vid:X4}"),
                _ => (catalog.FindByUsbVid(vid), $"VID USB {vid:X4}"),
            };

            if (byId is not null)
            {
                if (byName is not null && byName.Id != byId.Id)
                    return new BrandMatch(BrandCategory.Known, byName,
                        $"Nombre (el {how} es de {byId.Name}: probablemente copiado)");
                return new BrandMatch(BrandCategory.Known, byId, how);
            }
        }

        // El nombre va antes que el VID de chip: hay marcas reales (Glorious, Redragon...) sobre VIDs de Sino Wealth, etc.
        if (byName is not null)
            return new BrandMatch(BrandCategory.Known, byName, "Nombre / fabricante");

        if (d.VendorId is { } v2)
        {
            var chip = d.VendorIdSource == VendorIdSource.BluetoothSig ? catalog.FindBtChipVendor(v2) : catalog.FindChipVendor(v2);
            if (chip is not null)
                return new BrandMatch(BrandCategory.Generic, null, $"ID {v2:X4} de fabricante de chips", chip);
        }

        // VID desconocido: no lo llamamos "genérico" sin evidencia; queda como "no reconocida".
        return d.VendorId is null
            ? BrandMatch.Unknown
            : new BrandMatch(BrandCategory.Unknown, null, $"VID {d.VendorId:X4} no catalogado");
    }
}
