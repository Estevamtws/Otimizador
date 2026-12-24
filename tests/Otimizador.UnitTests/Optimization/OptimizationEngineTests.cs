using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Otimizador.Application.Optimization;
using Otimizador.Domain.Optimization;

namespace Otimizador.UnitTests.Optimization;

public class OptimizationEngineTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Previa_nao_altera_nem_registra()
    {
        var setting = new FakeSetting("0");
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting));

        var plan = await fixture.PlanAsync("a");

        Assert.Equal(PlanItemStatus.Ready, plan.Items.Single().Status);
        Assert.Equal(("0", "1"), (plan.Items[0].Preview!.Changes[0].Current, plan.Items[0].Preview!.Changes[0].Proposed));
        Assert.Equal(0, setting.Writes);
        Assert.Empty(fixture.Executions.Records);
    }

    [Fact]
    public async Task Backup_e_gravado_antes_da_alteracao()
    {
        var setting = new FakeSetting("0");
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting));
        ExecutionRecord? duringWrite = null;
        setting.BeforeWrite = () => duringWrite = fixture.Executions.Records.Single();

        var results = await fixture.RunAsync("a");

        Assert.Equal(ExecutionStatus.Started, duringWrite!.Status);
        Assert.Contains("\"0\"", duringWrite.OriginalState, StringComparison.Ordinal);
        Assert.Equal(ExecutionStatus.Applied, results.Single().Status);
        Assert.Equal(ExecutionStatus.Applied, fixture.Executions.Records.Single().Status);
        Assert.Equal("1", setting.Value);
    }

    [Fact]
    public async Task Autorizacao_recusa_operacao_fora_da_previa()
    {
        using var fixture = new EngineFixture(Descriptors.Setting("a", new FakeSetting("0")), Descriptors.Setting("b", new FakeSetting("0")));
        var plan = await fixture.PlanAsync("a");

        Assert.Throws<InvalidOperationException>(() => plan.Authorize(["a", "b"], []));
        Assert.Throws<InvalidOperationException>(() => plan.Authorize([], []));
    }

    [Fact]
    public async Task Irreversivel_exige_confirmacao_propria()
    {
        using var fixture = new EngineFixture(Descriptors.Action("a"));
        var plan = await fixture.PlanAsync("a");

        Assert.Throws<InvalidOperationException>(() => plan.Authorize(["a"], []));
        Assert.Single(plan.Authorize(["a"], ["a"]).Items);
    }

    [Fact]
    public async Task Autorizacao_vale_uma_vez_e_expira()
    {
        using var fixture = new EngineFixture(Descriptors.Setting("a", new FakeSetting("0")));
        var authorized = (await fixture.PlanAsync("a")).Authorize(["a"], []);
        await fixture.Engine.ExecuteAsync(authorized, fixture.Output, Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Engine.ExecuteAsync(authorized, fixture.Output, Token));

        using var other = new EngineFixture(Descriptors.Setting("a", new FakeSetting("0")));
        var expired = (await other.PlanAsync("a")).Authorize(["a"], []);
        other.Time.Now += OptimizationEngine.PlanValidity + TimeSpan.FromSeconds(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.Engine.ExecuteAsync(expired, other.Output, Token));
        Assert.Empty(other.Executions.Records);
    }

    [Fact]
    public async Task Mudanca_apos_a_previa_impede_a_execucao()
    {
        var setting = new FakeSetting("0");
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting));
        var authorized = (await fixture.PlanAsync("a")).Authorize(["a"], []);
        setting.Value = null;

        var results = await fixture.Engine.ExecuteAsync(authorized, fixture.Output, Token);

        Assert.Equal(ExecutionStatus.Failed, results.Single().Status);
        Assert.Equal(0, setting.Writes);
    }

    [Fact]
    public async Task Falha_desfaz_a_operacao_e_interrompe_as_seguintes()
    {
        FakeSetting partial = new("0", "primeiro"), failing = new("0", "segundo"), next = new("0");
        var failures = 1;
        failing.BeforeWrite = () =>
        {
            if (failures-- > 0)
            {
                throw new IOException("falha simulada");
            }
        };
        using var fixture = new EngineFixture(
            new SettingOperation(Descriptors.Create("a"), [(partial, "1"), (failing, "1")]), Descriptors.Setting("b", next));

        var results = await fixture.RunAsync("a", "b");

        Assert.Equal(ExecutionStatus.RevertedAfterFailure, results.Single().Status);
        Assert.Equal(("0", "0"), (partial.Value, failing.Value));
        Assert.Equal(0, next.Writes);
        Assert.Equal(ExecutionStatus.RevertedAfterFailure, fixture.Executions.Records.Single().Status);
    }

    [Fact]
    public async Task Resultado_nao_confirmado_e_tratado_como_falha()
    {
        using var fixture = new EngineFixture(Descriptors.Setting("a", new FakeSetting("0") { IgnoreWrites = true }));

        var results = await fixture.RunAsync("a");

        Assert.Equal(ExecutionStatus.RevertedAfterFailure, results.Single().Status);
        Assert.Contains("validação", results[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rollback_com_falha_fica_registrado_e_pode_ser_repetido()
    {
        var setting = new FakeSetting("0") { BeforeWrite = () => throw new IOException("disco") };
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting));

        var results = await fixture.RunAsync("a");

        Assert.Equal(ExecutionStatus.RollbackFailed, results.Single().Status);
        Assert.True(fixture.Executions.Records.Single().CanRollback);
    }

    [Fact]
    public async Task Cancelamento_desfaz_a_operacao_em_andamento()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        FakeSetting first = new("0", "primeiro"), second = new("0", "segundo");
        first.BeforeWrite = source.Cancel;
        using var fixture = new EngineFixture(new SettingOperation(Descriptors.Create("a"), [(first, "1"), (second, "1")]));
        var authorized = (await fixture.PlanAsync("a")).Authorize(["a"], []);

        var results = await fixture.Engine.ExecuteAsync(authorized, fixture.Output, source.Token);

        Assert.Equal(ExecutionStatus.RevertedAfterFailure, results.Single().Status);
        Assert.Equal("0", first.Value);
    }

    [Fact]
    public async Task Computador_gerenciado_bloqueia_alteracoes_de_sistema()
    {
        using var fixture = new EngineFixture(
            Descriptors.Setting("sistema", new FakeSetting("0"), organization: true), Descriptors.Setting("usuario", new FakeSetting("0")));
        fixture.Environment.IsOrganizationManaged.Returns(true);

        var plan = await fixture.PlanAsync("sistema", "usuario");

        Assert.Equal([PlanItemStatus.Blocked, PlanItemStatus.Ready], plan.Items.Select(item => item.Status));
    }

    [Fact]
    public async Task Windows_incompativel_e_valor_ja_aplicado_nao_sao_executados()
    {
        using var fixture = new EngineFixture(
            Descriptors.Setting("novo", new FakeSetting("0"), minimumBuild: 99999), Descriptors.Setting("pronto", new FakeSetting("1")));

        var plan = await fixture.PlanAsync("novo", "pronto");

        Assert.Equal([PlanItemStatus.Blocked, PlanItemStatus.AlreadyApplied], plan.Items.Select(item => item.Status));
        Assert.Throws<InvalidOperationException>(() => plan.Authorize(["pronto"], []));
    }

    [Fact]
    public async Task Recusa_do_uac_nao_altera_o_sistema()
    {
        var setting = new FakeSetting("0");
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting, administrator: true));
        fixture.Privileges.OpenSessionAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ElevationDeniedException());

        var results = await fixture.RunAsync("a");

        Assert.Equal(ExecutionStatus.Failed, results.Single().Status);
        Assert.Equal(0, setting.Writes);
        Assert.False(fixture.Executions.Records.Single().CanRollback);
    }

    [Fact]
    public async Task Uma_elevacao_atende_o_plano_e_so_as_operacoes_administrativas()
    {
        FakeSetting first = new("0"), second = new("0"), user = new("0");
        using var fixture = new EngineFixture(
            Descriptors.Setting("a", first, administrator: true), Descriptors.Setting("b", second, administrator: true),
            Descriptors.Setting("c", user));
        var session = Substitute.For<IElevatedSession>();
        session.ApplyAsync(Arg.Any<string>(), Arg.Any<OperationContext>(), Arg.Any<string>(), Arg.Any<IOperationOutput>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                (call.ArgAt<string>(0) == "a" ? first : second).Value = "1";
                return Task.CompletedTask;
            });
        fixture.Privileges.OpenSessionAsync(Arg.Any<CancellationToken>()).Returns(session);

        var results = await fixture.RunAsync("a", "b", "c");

        Assert.All(results, result => Assert.Equal(ExecutionStatus.Applied, result.Status));
        await fixture.Privileges.Received(1).OpenSessionAsync(Arg.Any<CancellationToken>());
        await session.Received(1).DisposeAsync();
        Assert.Equal((0, 1), (first.Writes, user.Writes));
    }

    [Fact]
    public async Task Rollback_restaura_inclusive_valor_que_nao_existia()
    {
        var setting = new FakeSetting(null);
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting));
        await fixture.RunAsync("a");

        var result = await fixture.Rollback.RollbackAsync(fixture.Executions.Records[0].Id, false, fixture.Output, Token);

        Assert.Equal(RollbackOutcome.Reverted, result.Outcome);
        Assert.Null(setting.Value);
        Assert.False(fixture.Executions.Records[0].CanRollback);
    }

    [Fact]
    public async Task Rollback_nao_sobrescreve_mudanca_externa_sem_confirmacao()
    {
        var setting = new FakeSetting("0");
        using var fixture = new EngineFixture(Descriptors.Setting("a", setting));
        await fixture.RunAsync("a");
        setting.Value = null;
        var id = fixture.Executions.Records[0].Id;

        var refused = await fixture.Rollback.RollbackAsync(id, false, fixture.Output, Token);
        Assert.Equal(RollbackOutcome.ChangedExternally, refused.Outcome);
        Assert.Null(setting.Value);

        var confirmed = await fixture.Rollback.RollbackAsync(id, true, fixture.Output, Token);
        Assert.Equal(RollbackOutcome.Reverted, confirmed.Outcome);
        Assert.Equal("0", setting.Value);
    }

    [Fact]
    public async Task Restauracao_total_desfaz_do_mais_recente_e_preserva_mudancas_externas()
    {
        FakeSetting first = new("0"), second = new(null), changed = new("0");
        using var fixture = new EngineFixture(
            Descriptors.Setting("a", first), Descriptors.Setting("b", second), Descriptors.Setting("c", changed), Descriptors.Action("d"));
        await fixture.RunAsync("a", "b", "c", "d");
        changed.Value = null;
        var order = new List<string>();
        first.BeforeWrite = () => order.Add("a");
        second.BeforeWrite = () => order.Add("b");

        var results = await fixture.Rollback.RollbackAllAsync(null, fixture.Output, Token);

        Assert.Equal([RollbackOutcome.ChangedExternally, RollbackOutcome.Reverted, RollbackOutcome.Reverted], results.Select(result => result.Outcome));
        Assert.Equal(["b", "a"], order);
        Assert.Equal(("0", null), (first.Value, second.Value));
    }

    [Fact]
    public async Task Restauracao_por_perfil_nao_toca_nos_outros()
    {
        FakeSetting first = new("0"), second = new("0");
        using var fixture = new EngineFixture(Descriptors.Setting("a", first), Descriptors.Setting("b", second));
        await fixture.RunAsync("a");
        var other = await fixture.Engine.PlanAsync("outro", ["b"], null, Token);
        await fixture.Engine.ExecuteAsync(other.Authorize(["b"], []), fixture.Output, Token);

        await fixture.Rollback.RollbackAllAsync("outro", fixture.Output, Token);

        Assert.Equal(("1", "0"), (first.Value, second.Value));
    }

    [Fact]
    public async Task Recusa_do_uac_na_restauracao_total_pergunta_uma_vez_e_mantem_o_registro()
    {
        using var fixture = new EngineFixture(
            Descriptors.Setting("a", new FakeSetting("0"), administrator: true), Descriptors.Setting("b", new FakeSetting("0"), administrator: true));
        fixture.Privileges.IsElevated.Returns(true);
        await fixture.RunAsync("a", "b");
        fixture.Privileges.IsElevated.Returns(false);
        fixture.Privileges.OpenSessionAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ElevationDeniedException());

        var results = await fixture.Rollback.RollbackAllAsync(null, fixture.Output, Token);

        Assert.All(results, result => Assert.Equal(RollbackOutcome.Failed, result.Outcome));
        await fixture.Privileges.Received(1).OpenSessionAsync(Arg.Any<CancellationToken>());
        Assert.All(fixture.Executions.Records, record => Assert.True(record.CanRollback));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"valor":"999"}""")]
    [InlineData("null")]
    public async Task Estado_original_adulterado_e_recusado(string state)
    {
        var setting = new FakeSetting("1");

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Descriptors.Setting("a", setting).RollbackAsync(state, new RecordingOutput(), Token));

        Assert.Equal(0, setting.Writes);
    }

    [Fact]
    public async Task Exportacao_contem_o_valor_original()
    {
        using var fixture = new EngineFixture(Descriptors.Setting("a", new FakeSetting("0")));
        await fixture.RunAsync("a");
        using var stream = new MemoryStream();

        await new BackupManager(fixture.Executions, fixture.Time).ExportAsync(stream, Token);

        var json = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        Assert.Contains("OriginalState", json, StringComparison.Ordinal);
        Assert.Contains("Applied", json, StringComparison.Ordinal);
    }
}
