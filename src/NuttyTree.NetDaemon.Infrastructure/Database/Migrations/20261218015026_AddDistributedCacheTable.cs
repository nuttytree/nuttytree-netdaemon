using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NuttyTree.NetDaemon.Infrastructure.Database.Migrations;

/// <summary>
/// The table of the SQL Server IDistributedCache (Microsoft.Extensions.Caching.SqlServer), it is created the same way
/// as the "dotnet sql-cache create" tool does. It is not part of the EF model, the cache library reads and writes it.
/// </summary>
/// <inheritdoc />
public partial class AddDistributedCacheTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Cache",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(449)", maxLength: 449, nullable: false, collation: "SQL_Latin1_General_CP1_CS_AS"),
                Value = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                ExpiresAtTime = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                SlidingExpirationInSeconds = table.Column<long>(type: "bigint", nullable: true),
                AbsoluteExpiration = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Cache", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "Index_ExpiresAtTime",
            schema: "dbo",
            table: "Cache",
            column: "ExpiresAtTime");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Cache",
            schema: "dbo");
    }
}
