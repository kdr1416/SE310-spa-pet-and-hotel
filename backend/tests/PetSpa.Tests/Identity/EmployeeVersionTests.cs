using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Entities.Identity;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;
public class EmployeeVersionTests
{
    [Fact]
    public async Task Detail_GrantMembershipAndMetadataChangesInvalidateEtag()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff");
        var before=await c.GetAsync($"/api/admin/employees/{id}"); Assert.Equal(200,(int)before.StatusCode); var original=before.Headers.ETag;
        await using var db=f.Database.CreateContext(); db.NhanVienQuyenSet.Add(new NhanVienQuyen{NhanVienId=id,MaQuyen="CARE_UPDATE",CapBoiId=await f.IdAsync("manager"),CapAt=f.Clock.UtcNow,CreatedAt=f.Clock.UtcNow,UpdatedAt=f.Clock.UtcNow}); await db.SaveChangesAsync();
        var added=await c.GetAsync($"/api/admin/employees/{id}"); Assert.NotEqual(original,added.Headers.ETag);
        await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ExecuteUpdateAsync(x=>x.SetProperty(e=>e.CapAt,f.Clock.UtcNow.AddSeconds(1)));
        var changed=await c.GetAsync($"/api/admin/employees/{id}"); Assert.NotEqual(added.Headers.ETag,changed.Headers.ETag);
    }
}
