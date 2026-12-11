using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Data.Configurations;

public sealed class EmailOutboxConfiguration : IEntityTypeConfiguration<EmailOutbox>
{
    public void Configure(EntityTypeBuilder<EmailOutbox> builder)
    {
        builder.ToTable("email_outbox", table => table.HasCheckConstraint(
            "ck_email_outbox_trang_thai_values", "trang_thai IN ('PENDING', 'SENDING', 'SENT', 'FAILED', 'DEAD')"));
        builder.HasKey(e => e.Id).HasName("pk_email_outbox");
        builder.Property(e => e.Id).HasColumnName("id").HasColumnType("integer").UseIdentityByDefaultColumn();
        builder.Property(e => e.Loai).HasColumnName("loai").HasColumnType("character varying(40)").HasMaxLength(40).IsRequired();
        builder.Property(e => e.DonDatLichId).HasColumnName("don_dat_lich_id").HasColumnType("integer");
        builder.Property(e => e.NguoiNhan).HasColumnName("nguoi_nhan").HasColumnType("character varying(254)").HasMaxLength(254).IsRequired();
        builder.Property(e => e.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb");
        builder.Property(e => e.DedupeKey).HasColumnName("dedupe_key").HasColumnType("character varying(200)").HasMaxLength(200);
        builder.Property(e => e.TrangThai).HasColumnName("trang_thai").HasConversion<string>().HasColumnType("character varying(10)").HasMaxLength(10).IsRequired().HasDefaultValue(EmailOutboxStatus.PENDING);
        builder.Property(e => e.SoLanThu).HasColumnName("so_lan_thu").HasColumnType("integer").HasDefaultValue(0);
        builder.Property(e => e.GuiLucSomNhat).HasColumnName("gui_luc_som_nhat").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(e => e.KhoaDen).HasColumnName("khoa_den").HasColumnType("timestamp with time zone");
        builder.Property(e => e.LoiCuoi).HasColumnName("loi_cuoi").HasColumnType("character varying(500)").HasMaxLength(500);
        builder.Property(e => e.SentAt).HasColumnName("sent_at").HasColumnType("timestamp with time zone");
        builder.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        builder.HasOne(e => e.DonDatLich).WithMany(e => e.EmailOutboxDonDatLichItems)
            .HasForeignKey(e => e.DonDatLichId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_email_outbox_don_dat_lich_id");
        builder.HasIndex(e => e.DedupeKey).HasDatabaseName("ix_email_outbox_dedupe_key").IsUnique().HasFilter("dedupe_key IS NOT NULL");
        builder.HasIndex(e => new { e.TrangThai, e.GuiLucSomNhat }).HasDatabaseName("ix_email_outbox_trang_thai_gui_luc_som_nhat");
        builder.HasIndex(e => e.DonDatLichId).HasDatabaseName("ix_email_outbox_services_changed_pending")
            .IsUnique().HasFilter("loai = 'SERVICES_CHANGED' AND trang_thai = 'PENDING'");
        builder.HasIndex(e => new { e.DonDatLichId, e.Id }, "ix_email_outbox_booking_latest");
    }
}
