namespace JobTrack.Database.ContractTests;

using AwesomeAssertions;
using Npgsql;
using TestSupport;

/// <summary>
///     ADR 0072: a deployed JobTrack database turns JIT off for every session. PostgreSQL 18 (Cloud
///     SQL) defaults <c>jit</c> to on; PostgreSQL 19 defaults it to off. The database-level setting
///     makes both majors run the same way.
/// </summary>
public sealed class PostgreSqlJitSettingTests : IAsyncLifetime
{
	private const string JitOffSetting = "jit=off";
	private const string ApplicationVersion = "1.2.3";
	private const string AppliedBy = "test-runner";

	private readonly PostgreSqlDatabaseFixture database = new();

	public Task InitializeAsync() => database.InitializeAsync();

	public Task DisposeAsync() => database.DisposeAsync();

	[Fact]
	public async Task Deploy_stores_jit_off_as_a_database_level_setting()
	{
		await DeployAsync();

		await using var connection = new NpgsqlConnection(database.ConnectionString);
		await connection.OpenAsync();
		await using var command = connection.CreateCommand();
		command.CommandText = """
							  SELECT setconfig
							  FROM pg_db_role_setting
							  JOIN pg_database ON pg_database.oid = pg_db_role_setting.setdatabase
							  WHERE pg_database.datname = current_database() AND pg_db_role_setting.setrole = 0;
							  """;
		var settings = (string[]?)await command.ExecuteScalarAsync();

		settings.Should().Equal(JitOffSetting);
	}

	[Fact]
	public async Task A_new_session_on_a_deployed_database_has_jit_off()
	{
		await DeployAsync();

		// Unpooled: a pooled connection may reuse the deploy's own session, which predates the setting.
		var freshSession = new NpgsqlConnectionStringBuilder(database.ConnectionString) {
			Pooling = false,
		};
		await using var connection = new NpgsqlConnection(freshSession.ConnectionString);
		await connection.OpenAsync();
		await using var command = connection.CreateCommand();
		command.CommandText = "SHOW jit;";
		var jit = (string?)await command.ExecuteScalarAsync();

		jit.Should().Be("off");
	}

	[Fact]
	public async Task The_deploying_session_has_jit_off_after_deploy()
	{
		await using var connection = new NpgsqlConnection(database.ConnectionString);
		await connection.OpenAsync();
		var scripts = SchemaVersionScriptLoader.Load(RepositoryPaths.SchemaVersionsDirectory(SchemaProvider.PostgreSql));
		var deployer = new SchemaDeployer(
			connection, new PostgreSqlSchemaVersionStore(), new PostgreSqlDeploymentLockStrategy(), ApplicationVersion, AppliedBy);
		await deployer.DeployAsync(scripts, CancellationToken.None);

		await using var command = connection.CreateCommand();
		command.CommandText = "SHOW jit;";
		var jit = (string?)await command.ExecuteScalarAsync();

		jit.Should().Be("off");
	}

	private Task DeployAsync() =>
		Program.DeployAsync(
			new() {
				Provider = SchemaProvider.PostgreSql,
				ConnectionString = database.ConnectionString,
				ScriptsRoot = RepositoryPaths.SchemaVersionsDirectory(SchemaProvider.PostgreSql),
			},
			CancellationToken.None);
}
