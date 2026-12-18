using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinAlys.Migrations
{
    /// <inheritdoc />
    public partial class FixExpenseDescriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // "Ödeme: Nakit", "Ödeme: Kredi Kartı" vb. eski description değerlerini temizle.
            // Açıklama sütununda VendorName gösterileceği için Description'ı sade bırak.
            migrationBuilder.Sql(@"
                UPDATE [Expenses]
                SET [Description] = 
                    CASE
                        -- 'Ödeme: Nakit · <not>' → sadece notu bırak
                        WHEN [Description] LIKE 'Ödeme: % · %'
                            THEN SUBSTRING([Description],
                                           CHARINDEX(' · ', [Description]) + 3,
                                           LEN([Description]))
                        -- 'Ödeme: Nakit' (not yok) → NULL yap
                        WHEN [Description] LIKE 'Ödeme: %'
                            THEN NULL
                        -- diğerleri değişmesin
                        ELSE [Description]
                    END
                WHERE [Description] LIKE 'Ödeme: %';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri alınamaz veri değişikliği — Down boş bırakıldı.
        }
    }
}
