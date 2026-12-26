namespace RequestManagement.WarehouseScan.Models;

public sealed record ReferencePickerItem(
    int Id,
    string Title,
    string Subtitle,
    string SearchText);
