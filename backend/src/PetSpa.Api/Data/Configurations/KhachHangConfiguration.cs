using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PetSpa.Core.Enums;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Scheduling;

namespace PetSpa.Api.Data.Configurations;

public sealed class KhachHangConfiguration : IEntityTypeConfiguration<KhachHang>
{
    public void Configure(EntityTypeBuilder<KhachHang> builder)
    {
        builder.ToTable("khach_hang", table => table.HasCheckConstraint(
            "ck_khach_hang_muc_canh_bao_values", "muc_canh_bao IN ('NONE', 'WARNING', 'BLOCKED')"));
        builder.HasKey(e => e.Id).HasName("pk_khach_hang");
        builder.Property(e => e.Id).HasColumnName("id").HasColumnType("integer").IsRequired(true).UseIdentityByDefaultColumn();
        builder.Property(e => e.HoTen).HasColumnName("ho_ten").HasColumnType("character varying(150)").HasMaxLength(150).IsRequired(true);
        builder.Property(e => e.SoDienThoai).HasColumnName("so_dien_thoai").HasColumnType("character varying(15)").HasMaxLength(15).IsRequired(true);
        builder.Property(e => e.Email).HasColumnName("email").HasColumnType("character varying(254)").HasMaxLength(254).IsRequired(true);
        builder.Property(e => e.MucCanhBao).HasColumnName("muc_canh_bao").HasConversion<string>().HasColumnType("character varying(10)").HasMaxLength(10).IsRequired().HasDefaultValue(CustomerRiskLevel.NONE);
        builder.Property(e => e.LyDoCanhBao).HasColumnName("ly_do_canh_bao").HasColumnType("character varying(500)").HasMaxLength(500);
        builder.Property(e => e.CanhBaoBoiId).HasColumnName("canh_bao_boi_id").HasColumnType("integer");
        builder.Property(e => e.CanhBaoAt).HasColumnName("canh_bao_at").HasColumnType("timestamp with time zone");
        builder.HasOne(e => e.CanhBaoBoi).WithMany(e => e.KhachHangCanhBaoBoiItems).HasForeignKey(e => e.CanhBaoBoiId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_khach_hang_canh_bao_boi_id");
        builder.HasIndex(e => e.CanhBaoBoiId).HasDatabaseName("ix_khach_hang_canh_bao_boi_id");
        builder.Property(e => e.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired(true).HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired(true).HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.HasIndex(e => e.SoDienThoai).HasDatabaseName("ix_khach_hang_so_dien_thoai");
    }
}
