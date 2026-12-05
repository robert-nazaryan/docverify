using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocVerify.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExtraction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExtractionJson",
                table: "documents",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "ReviewReasons",
                table: "documents",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "documents",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExtractionJson",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ReviewReasons",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "documents");
        }
    }
}
