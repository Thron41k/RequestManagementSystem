using RequestManagement.Common.Models;

namespace RequestManagement.Common.Interfaces;

public interface IMaterialsInUseService
{
    Task<List<MaterialsInUse>> GetAllMaterialsInUseAsync(int financiallyResponsiblePersonId, string filter = "");
    Task<List<MaterialsInUse>> GetAllMaterialsInUseForOffAsync(int financiallyResponsiblePersonId, DateTime date);

    Task<List<MaterialsInUse>> GetAllMaterialsInUseForOffAsync(
        int financiallyResponsiblePersonId,
        DateTime dateFrom,
        DateTime dateTo) =>
        throw new NotSupportedException("Фильтрация материалов по периоду не реализована этим сервисом.");

    Task<int> CreateMaterialsInUseAsync(MaterialsInUse materialsInUse);
    Task<bool> UploadMaterialsInUseAsync(List<MaterialsInUseForUpload> materialsInUse);
    Task<bool> UpdateMaterialsInUseAsync(MaterialsInUse materialsInUse);
    Task<bool> UpdateMaterialsInUseAnyAsync(List<MaterialsInUse> materialsInUseAny);
    Task<bool> DeleteMaterialsInUseAsync(int id);
    Task<bool> CreateMaterialsInUseAnyAsync(IEnumerable<MaterialsInUse> materialsInUseList);
}