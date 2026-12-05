using System.Data;
using SportsWeek.Infrastructure.Data;
using Xunit;

namespace SportsWeek.Tests;

public class RecordMapperTests
{
    private sealed record Person(Guid Id, string DisplayName, int? Age, DateTime CreatedAtUtc, bool IsActive);
    private sealed record Counts(int Total, int Pending);

    private static IDataReader Reader(DataTable t) => t.CreateDataReader();
    private static DataTable Table(params (string name, Type type)[] cols) { var t = new DataTable(); foreach (var (n, ty) in cols) t.Columns.Add(n, ty); return t; }

    [Fact]
    public void Maps_snake_case_columns_in_any_order_onto_a_positional_record()
    {
        var t = Table(("created_at_utc", typeof(DateTime)), ("is_active", typeof(bool)), ("display_name", typeof(string)), ("id", typeof(Guid)), ("age", typeof(int)));
        var id = Guid.NewGuid(); var when = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        t.Rows.Add(when, true, "Ali Haider", id, 21);
        var p = Assert.Single(RecordMapper.ReadAll<Person>(Reader(t)));
        Assert.Equal(id, p.Id); Assert.Equal("Ali Haider", p.DisplayName); Assert.Equal(21, p.Age); Assert.Equal(when, p.CreatedAtUtc); Assert.True(p.IsActive);
    }

    [Fact]
    public void Null_becomes_null_for_nullable_members_and_extra_columns_are_ignored()
    {
        var t = Table(("id", typeof(Guid)), ("display_name", typeof(string)), ("age", typeof(int)), ("created_at_utc", typeof(DateTime)), ("is_active", typeof(bool)), ("unused_column", typeof(string)));
        t.Rows.Add(Guid.NewGuid(), "N", DBNull.Value, DateTime.UtcNow, false, "x");
        var p = RecordMapper.ReadAll<Person>(Reader(t))[0]; Assert.Null(p.Age);
    }

    [Fact]
    public void Null_in_a_non_nullable_member_fails_loudly_with_the_column_name()
    {
        var t = Table(("id", typeof(Guid)), ("display_name", typeof(string)), ("age", typeof(int)), ("created_at_utc", typeof(DateTime)), ("is_active", typeof(bool)));
        t.Rows.Add(Guid.NewGuid(), "N", 3, DBNull.Value, true);
        var ex = Assert.Throws<InvalidOperationException>(() => RecordMapper.ReadAll<Person>(Reader(t)));
        Assert.Contains("created_at_utc", ex.Message);
    }

    [Fact]
    public void A_missing_column_names_what_is_missing()
    {
        var t = Table(("id", typeof(Guid)), ("display_name", typeof(string)));
        var ex = Assert.Throws<InvalidOperationException>(() => RecordMapper.ReadAll<Person>(Reader(t)));
        Assert.Contains("CreatedAtUtc", ex.Message); Assert.Contains("Person", ex.Message);
    }

    [Fact]
    public void Numbers_are_converted_leniently_and_guids_parsed_from_text()
    {
        var t = Table(("total", typeof(long)), ("pending", typeof(short))); t.Rows.Add(7L, (short)2);
        var c = RecordMapper.ReadAll<Counts>(Reader(t))[0]; Assert.Equal(7, c.Total); Assert.Equal(2, c.Pending);
        var g = Table(("id", typeof(string)), ("display_name", typeof(string)), ("age", typeof(int)), ("created_at_utc", typeof(DateTimeOffset)), ("is_active", typeof(bool)));
        var id = Guid.NewGuid(); g.Rows.Add(id.ToString(), "G", 1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(5)), true);
        var p = RecordMapper.ReadAll<Person>(Reader(g))[0]; Assert.Equal(id, p.Id); Assert.Equal(new DateTime(2025, 12, 31, 19, 0, 0, DateTimeKind.Utc), p.CreatedAtUtc);
    }

    [Fact]
    public void Single_and_single_or_default_enforce_row_counts()
    {
        var none = Table(("total", typeof(int)), ("pending", typeof(int)));
        Assert.Null(RecordMapper.ReadSingleOrDefault<Counts>(Reader(none)));
        Assert.Throws<InvalidOperationException>(() => RecordMapper.ReadSingle<Counts>(Reader(none)));
        var two = Table(("total", typeof(int)), ("pending", typeof(int))); two.Rows.Add(1, 1); two.Rows.Add(2, 2);
        Assert.Throws<InvalidOperationException>(() => RecordMapper.ReadSingle<Counts>(Reader(two)));
        Assert.Throws<InvalidOperationException>(() => RecordMapper.ReadSingleOrDefault<Counts>(Reader(two)));
        Assert.Empty(RecordMapper.ReadAll<Counts>(Reader(none)));
    }
}
