using System.Text;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;
public class EmployeeRequestGateTests
{
    [Theory][InlineData("staff")][InlineData("adminNoGrant")][InlineData("staffLegacy")]
    public async Task Management_UnauthorizedMalformedInput_Returns403(string actor)
    {
        await using var f = await CreateAsync(); using var c = await f.ClientAsync(actor);
        using var req = new HttpRequestMessage(HttpMethod.Get,"/api/admin/employees/not-an-id?trang=oops") { Content = new StringContent("{",Encoding.UTF8,"application/json") };
        await AssertErrorAsync(await c.SendAsync(req),403,"FORBIDDEN");
    }
    [Fact]
    public async Task NoJwt_MalformedInput_Returns401()
    { await using var f = await CreateAsync(); using var c=f.Factory.CreateClient(new(){BaseAddress=new("https://localhost")}); await AssertErrorAsync(await c.GetAsync("/api/admin/employees/not-an-id"),401,"UNAUTHENTICATED"); }
}
