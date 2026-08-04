using ECommerce.Application.DTOs.Admin;

namespace ECommerce.Web.Models;

public class AdminProductosIndexViewModel
{
    public IReadOnlyList<ProductoAdminDto> Productos { get; set; } = [];
    public bool SoloStockBajo { get; set; }
}
