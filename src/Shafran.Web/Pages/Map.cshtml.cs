using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shafran.Web.Data;
using Shafran.Web.Services;

namespace Shafran.Web.Pages;

/// map.php — филиалы на карте (Leaflet), координаты берутся из Branches
public class MapModel(AppDb db, UserCtx u) : AppPage(db, u)
{
    public string Json { get; set; } = "[]";

    public async Task OnGetAsync()
    {
        var list = await Db.Branches.AsNoTracking().Where(x => x.IsActive && x.Lat != null && x.Lng != null)
            .Select(x => new { lat = x.Lat, lng = x.Lng, name = x.Name, id = x.Id }).ToListAsync();
        Json = JsonSerializer.Serialize(list).Replace("</", "<\\/");
    }
}
