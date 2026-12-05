using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Reflection;

namespace SportsWeek.Infrastructure.Data;

/// <summary>
/// Maps database rows (snake_case columns, any column order) onto positional records by matching constructor parameter names
/// with underscores and case ignored: <c>display_name</c> → <c>DisplayName</c>. Dapper's built-in constructor mapping requires identical
/// names AND order, so it cannot be used with PostgreSQL naming. This class depends only on System.Data and is unit-tested offline.
/// </summary>
public static class RecordMapper
{
    private sealed record Plan(ConstructorInfo Ctor, int[] Ordinals, ParameterInfo[] Parameters, string[] Columns);
    private static readonly ConcurrentDictionary<string, Plan> Plans = new();

    private static string Norm(string s) => s.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();

    public static List<T> ReadAll<T>(IDataReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var plan = PlanFor(typeof(T), reader);
        var list = new List<T>();
        while (reader.Read()) list.Add((T)Build(plan, reader));
        return list;
    }

    /// <summary>Exactly one row, otherwise throws (like Dapper's QuerySingle).</summary>
    public static T ReadSingle<T>(IDataReader reader)
    {
        var all = ReadAll<T>(reader);
        return all.Count == 1 ? all[0] : throw new InvalidOperationException($"Expected exactly one row of {typeof(T).Name} but got {all.Count}.");
    }

    public static T? ReadSingleOrDefault<T>(IDataReader reader) where T : class
    {
        var all = ReadAll<T>(reader);
        return all.Count switch { 0 => null, 1 => all[0], _ => throw new InvalidOperationException($"Expected at most one row of {typeof(T).Name} but got {all.Count}.") };
    }

    private static Plan PlanFor(Type type, IDataRecord reader)
    {
        var cols = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        var key = type.FullName + "|" + string.Join(",", cols);
        return Plans.GetOrAdd(key, _ =>
        {
            var byName = new Dictionary<string, int>();
            for (var i = 0; i < cols.Length; i++) byName.TryAdd(Norm(cols[i]), i);   // first wins on duplicates
            foreach (var ctor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OrderByDescending(c => c.GetParameters().Length))
            {
                var ps = ctor.GetParameters();
                if (ps.Length == 0 || ps.Any(p => !byName.ContainsKey(Norm(p.Name!)))) continue;
                return new Plan(ctor, ps.Select(p => byName[Norm(p.Name!)]).ToArray(), ps, cols);
            }
            var wanted = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault()?.GetParameters().Select(p => p.Name!) ?? [];
            var missing = wanted.Where(w => !byName.ContainsKey(Norm(w))).ToArray();
            throw new InvalidOperationException($"Cannot map columns [{string.Join(", ", cols)}] to {type.Name}: missing [{string.Join(", ", missing)}].");
        });
    }

    private static object Build(Plan plan, IDataRecord r)
    {
        var args = new object?[plan.Parameters.Length];
        for (var i = 0; i < args.Length; i++) args[i] = Convert(r.GetValue(plan.Ordinals[i]), plan.Parameters[i], plan.Columns[plan.Ordinals[i]]);
        return plan.Ctor.Invoke(args);
    }

    private static object? Convert(object value, ParameterInfo p, string column)
    {
        var target = Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
        if (value is DBNull)
        {
            if (target.IsValueType && Nullable.GetUnderlyingType(p.ParameterType) is null)
                throw new InvalidOperationException($"Column '{column}' is NULL but '{p.Name}' ({p.ParameterType.Name}) is not nullable.");
            return null;
        }
        if (target.IsInstanceOfType(value)) return value;
        if (target == typeof(Guid) && value is string g) return Guid.Parse(g);
        if (target == typeof(DateTime) && value is DateTimeOffset dto) return dto.UtcDateTime;
        if (target.IsEnum) return value is string s ? Enum.Parse(target, s, true) : Enum.ToObject(target, value);
        return System.Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }
}
