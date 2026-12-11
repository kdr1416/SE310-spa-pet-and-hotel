using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PetSpa.Api.Migrations
{
    /// <inheritdoc />
    public partial class Sprint3EnterpriseReadiness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Production has no DbInitializer. Fail before any schema/seed change if
            // the separately provisioned installation has no active ADMIN actor.
            migrationBuilder.Sql("""
                LOCK TABLE nhan_vien IN SHARE ROW EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM nhan_vien WHERE vai_tro = 'ADMIN' AND is_active) THEN
                        RAISE EXCEPTION 'Sprint3EnterpriseReadiness requires an active ADMIN before migration; bootstrap Production separately.';
                    END IF;
                END $$;
                """);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "canh_bao_at",
                table: "khach_hang",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "canh_bao_boi_id",
                table: "khach_hang",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ly_do_canh_bao",
                table: "khach_hang",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "muc_canh_bao",
                table: "khach_hang",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.CreateTable(
                name: "email_outbox",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    loai = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    don_dat_lich_id = table.Column<int>(type: "integer", nullable: true),
                    nguoi_nhan = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    dedupe_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    trang_thai = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "PENDING"),
                    so_lan_thu = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    gui_luc_som_nhat = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    khoa_den = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    loi_cuoi = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_email_outbox", x => x.id);
                    table.CheckConstraint("ck_email_outbox_trang_thai_values", "trang_thai IN ('PENDING', 'SENDING', 'SENT', 'FAILED', 'DEAD')");
                    table.ForeignKey(
                        name: "fk_email_outbox_don_dat_lich_id",
                        column: x => x.don_dat_lich_id,
                        principalTable: "don_dat_lich",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_khach_hang_canh_bao_boi_id",
                table: "khach_hang",
                column: "canh_bao_boi_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_khach_hang_muc_canh_bao_values",
                table: "khach_hang",
                sql: "muc_canh_bao IN ('NONE', 'WARNING', 'BLOCKED')");

            migrationBuilder.CreateIndex(
                name: "ix_email_outbox_dedupe_key",
                table: "email_outbox",
                column: "dedupe_key",
                unique: true,
                filter: "dedupe_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_email_outbox_services_changed_pending",
                table: "email_outbox",
                column: "don_dat_lich_id",
                unique: true,
                filter: "loai = 'SERVICES_CHANGED' AND trang_thai = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "ix_email_outbox_trang_thai_gui_luc_som_nhat",
                table: "email_outbox",
                columns: new[] { "trang_thai", "gui_luc_som_nhat" });

            migrationBuilder.AddForeignKey(
                name: "fk_khach_hang_canh_bao_boi_id",
                table: "khach_hang",
                column: "canh_bao_boi_id",
                principalTable: "nhan_vien",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                INSERT INTO quyen (ma_quyen, ten_quyen)
                VALUES ('CUSTOMER_RISK_MANAGE', 'CUSTOMER_RISK_MANAGE'), ('REPORT_READ', 'REPORT_READ')
                ON CONFLICT DO NOTHING;

                INSERT INTO nhan_vien_quyen (nhan_vien_id, ma_quyen, cap_boi_id, cap_at)
                SELECT admin.id, permission.ma_quyen,
                    (SELECT min(id) FROM nhan_vien WHERE vai_tro = 'ADMIN' AND is_active), now()
                FROM nhan_vien AS admin
                CROSS JOIN (VALUES ('CUSTOMER_RISK_MANAGE'), ('REPORT_READ')) AS permission(ma_quyen)
                WHERE admin.vai_tro = 'ADMIN'
                ON CONFLICT DO NOTHING;

                INSERT INTO cau_hinh_he_thong (khoa, gia_tri, phien_ban, sua_boi_id)
                SELECT 'CUSTOMER_RISK_THRESHOLD', '2'::jsonb, 1, id
                FROM nhan_vien WHERE vai_tro = 'ADMIN' AND is_active ORDER BY id LIMIT 1
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve seed rows: ON CONFLICT may have reused pre-existing grants
            // or configuration. A rollback cannot safely establish their ownership.
            migrationBuilder.DropForeignKey(
                name: "fk_khach_hang_canh_bao_boi_id",
                table: "khach_hang");

            migrationBuilder.DropTable(
                name: "email_outbox");

            migrationBuilder.DropIndex(
                name: "ix_khach_hang_canh_bao_boi_id",
                table: "khach_hang");

            migrationBuilder.DropCheckConstraint(
                name: "ck_khach_hang_muc_canh_bao_values",
                table: "khach_hang");

            migrationBuilder.DropColumn(
                name: "canh_bao_at",
                table: "khach_hang");

            migrationBuilder.DropColumn(
                name: "canh_bao_boi_id",
                table: "khach_hang");

            migrationBuilder.DropColumn(
                name: "ly_do_canh_bao",
                table: "khach_hang");

            migrationBuilder.DropColumn(
                name: "muc_canh_bao",
                table: "khach_hang");
        }
    }
}
