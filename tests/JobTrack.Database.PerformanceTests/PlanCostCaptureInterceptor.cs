namespace JobTrack.Database.PerformanceTests;

using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

/// <summary>
///     Plans every reader command whose text contains <see cref="marker" /> with <c>EXPLAIN (FORMAT JSON)</c>,
///     on the same connection and with the same parameters, and records the planner's total estimated cost
///     beside the command text. Execution then proceeds unchanged.
/// </summary>
internal sealed class PlanCostCaptureInterceptor(string marker) : DbCommandInterceptor
{
	private const string ExplainPrefix = "EXPLAIN (FORMAT JSON) ";
	private const string PlanProperty = "Plan";
	private const string TotalCostProperty = "Total Cost";

	private readonly List<PlannedCommand> plannedCommands = [];

	internal IReadOnlyList<PlannedCommand> PlannedCommands => plannedCommands;

	public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
		DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
		CancellationToken cancellationToken = default)
	{
		if (command.CommandText.Contains(marker, StringComparison.Ordinal)) {
			plannedCommands.Add(new(command.CommandText, await TotalCostAsync((NpgsqlCommand)command, cancellationToken)));
		}

		return result;
	}

	private static async Task<decimal> TotalCostAsync(NpgsqlCommand command, CancellationToken cancellationToken)
	{
		await using var explain = new NpgsqlCommand(ExplainPrefix + command.CommandText, command.Connection, command.Transaction);
		foreach (NpgsqlParameter parameter in command.Parameters) {
			_ = explain.Parameters.Add(parameter.Clone());
		}

		var json = (string)(await explain.ExecuteScalarAsync(cancellationToken))!;
		using var document = JsonDocument.Parse(json);
		return document.RootElement[0].GetProperty(PlanProperty).GetProperty(TotalCostProperty).GetDecimal();
	}

	internal sealed record PlannedCommand(string CommandText, decimal TotalCost);
}
