namespace EMG.Domain.Entities;

public static class ProjectTypeCatalog
{
    public const string Structural = "Structural";
    public const string Finishing = "Finishing";
    public const string GeneralSiteSection = "أعمال الموقع";

    public static string? Normalize(string? value) => new[] { Structural, Finishing }
        .FirstOrDefault(type => string.Equals(type, value?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool IsSupported(string? value) =>
        string.Equals(value, Structural, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, Finishing, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> DefaultSections(string? projectType) =>
        string.Equals(projectType, Finishing, StringComparison.OrdinalIgnoreCase)
            ? ["أعمال الموقع", "الجبس", "السباكة", "الكهرباء", "المحارة", "الأرضيات"]
            : string.Equals(projectType, Structural, StringComparison.OrdinalIgnoreCase)
                ? ["أعمال الموقع", "الحفر", "الخرسانة", "الحديد"]
                : [];

    public static string Classification(string section) => section switch
    {
        "الحفر" => "الحفر",
        "الخرسانة" => "الخرسانة",
        "الحديد" => "الحديد",
        "أعمال الموقع" => "أعمال الموقع",
        _ => "التشطيبات"
    };

    public static bool IsGeneralSiteExpense(string? name, string? classification) =>
        string.Equals(name?.Trim(), GeneralSiteSection, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(classification?.Trim(), GeneralSiteSection, StringComparison.OrdinalIgnoreCase);
}
