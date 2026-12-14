namespace PetSpa.Core.DTOs.Care;

public sealed record PageBookingPet(IReadOnlyList<CareTaskBookingPet> Items, int Trang, int KichThuocTrang, int TongSo);
