using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PetSpa.Api.Migrations
{
    /// <inheritdoc />
    public partial class AmendHotelDayStay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ca_tra_id",
                table: "don_dat_lich",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "phi_cham_soc_moi_dem",
                table: "chi_tiet_don",
                type: "numeric(14,0)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "viec_cham_soc",
                table: "chi_tiet_don",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_don_dat_lich_ca_tra_id",
                table: "don_dat_lich",
                column: "ca_tra_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_chi_tiet_don_phi_cham_soc_moi_dem_nonnegative",
                table: "chi_tiet_don",
                sql: "phi_cham_soc_moi_dem >= 0");

            migrationBuilder.AddForeignKey(
                name: "fk_don_dat_lich_ca_tra_id",
                table: "don_dat_lich",
                column: "ca_tra_id",
                principalTable: "khung_gio_dat_lich",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_don_dat_lich_ca_tra_id",
                table: "don_dat_lich");

            migrationBuilder.DropIndex(
                name: "IX_don_dat_lich_ca_tra_id",
                table: "don_dat_lich");

            migrationBuilder.DropCheckConstraint(
                name: "ck_chi_tiet_don_phi_cham_soc_moi_dem_nonnegative",
                table: "chi_tiet_don");

            migrationBuilder.DropColumn(
                name: "ca_tra_id",
                table: "don_dat_lich");

            migrationBuilder.DropColumn(
                name: "phi_cham_soc_moi_dem",
                table: "chi_tiet_don");

            migrationBuilder.DropColumn(
                name: "viec_cham_soc",
                table: "chi_tiet_don");
        }
    }
}
