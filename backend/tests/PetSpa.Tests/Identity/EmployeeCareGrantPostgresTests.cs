using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;
public class EmployeeCareGrantPostgresTests
{
    [Theory][InlineData(PetCareState.NOT_ARRIVED)][InlineData(PetCareState.WAITING)][InlineData(PetCareState.IN_PROGRESS)][InlineData(PetCareState.PAUSED)][InlineData(PetCareState.READY)]
    public async Task RevokeCare_OpenPet_Returns409(PetCareState state)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(1,60,true);var petId=await f.SeedCarePetAsync(shift,state);using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},await EtagAsync(c,id)),409,"INVALID_TRANSITION");
        await using var db=f.Database.CreateContext();Assert.Equal(id,(await db.ChiTietDonSet.SingleAsync(x=>x.Id==petId)).NhanVienId);Assert.True(await db.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE"));Assert.Equal(0,await db.AuditLogSet.CountAsync());
    }
    [Theory][InlineData(PetCareState.DONE)][InlineData(PetCareState.CANCELLED)]
    public async Task RevokeCare_TerminalHistoryDoesNotBlock(PetCareState state)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(1,60,true);await f.SeedCarePetAsync(shift,state);using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");Assert.Equal(200,(int)(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},await EtagAsync(c,id))).StatusCode);
    }
    [Theory][InlineData(1,60,false,0,409)][InlineData(1,300,true,0,409)][InlineData(1,180,true,0,200)][InlineData(0,0,false,0,200)][InlineData(1,300,false,-1,200)][InlineData(1,300,true,1,409)]
    public async Task RevokeCare_ProtectsCurrentAndFutureCommittedCapacity(int pets,int minutes,bool other,int dayOffset,int status)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(pets,minutes,other,dayOffset);using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},await EtagAsync(c,id));
        if(status==409)await AssertErrorAsync(r,409,"CAPACITY_EXCEEDED");else Assert.Equal(200,(int)r.StatusCode);
        await using var db=f.Database.CreateContext();var slot=await db.KhungGioDatLichSet.SingleAsync(x=>x.Id==shift.SlotId);Assert.Equal(pets,slot.SlotDaDat);Assert.Equal(minutes,slot.PhutDaGiu);Assert.Equal(ShiftRegistrationState.APPROVED,(await db.DangKyCaSet.SingleAsync(x=>x.Id==shift.RegistrationId)).TrangThai);
    }
    [Fact]
    public async Task RevokeCare_HotelPetStillPresentIsProtected_WithoutChangingRooms()
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(0,0,true,-1);var pet=await f.SeedCarePetAsync(shift,PetCareState.WAITING,true);using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},await EtagAsync(c,id)),409,"INVALID_TRANSITION");
        await using var db=f.Database.CreateContext();Assert.Equal(2,(await db.LoaiPhongSet.SingleAsync()).SoLuongPhong);Assert.Null((await db.ChiTietDonSet.SingleAsync(x=>x.Id==pet)).TraLaiAt);
    }
    [Fact]
    public async Task RevokeSchedule_PreservesPendingApprovedAssignmentsAndBooking()
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(1,60,true);var pet=await f.SeedCarePetAsync(shift,PetCareState.IN_PROGRESS);var id=await f.IdAsync("staff");
        await using var db=f.Database.CreateContext();db.DangKyCaSet.Add(new DangKyCa{Ngay=shift.Day.AddDays(1),CaLamViecId=shift.ShiftId,DotId=shift.WindowId,NhanVienId=id,TrangThai=ShiftRegistrationState.PENDING});await db.SaveChangesAsync();using var staff=await f.ClientAsync("staff");using var c=await f.ClientAsync("manager");
        var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"CARE_UPDATE"},lyDo="Stop self registration"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);Assert.Equal(2,await db.DangKyCaSet.CountAsync(x=>x.NhanVienId==id));Assert.Equal(id,(await db.ChiTietDonSet.SingleAsync(x=>x.Id==pet)).NhanVienId);Assert.Equal(1,await db.DonDatLichSet.CountAsync());
        await AssertErrorAsync(await staff.GetAsync("/api/internal/work-schedule?tuNgay=2035-01-02&denNgay=2035-01-03"),403,"FORBIDDEN");await AssertErrorAsync(await staff.PostAsJsonAsync("/api/internal/shift-registrations",new{requestId=Guid.NewGuid(),ngay="2035-01-03",maCa=shift.ShiftId}),403,"FORBIDDEN");
    }
    [Fact]
    public async Task KeepingCareWhileAddingGrantDoesNotRunRemovalGuard()
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(1,60,false);await f.SeedCarePetAsync(shift,PetCareState.IN_PROGRESS);using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");Assert.Equal(200,(int)(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"CARE_UPDATE","SCHEDULE_REGISTER","PHOTO_UPLOAD"},lyDo="Add photo"},await EtagAsync(c,id))).StatusCode);
    }
}
