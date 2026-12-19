using System;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;

namespace BolaoVille.Tests;

/// <summary>Cláusula 3 do contrato: até R$ 400 por participante em cada concurso, exceto o administrador.</summary>
public class LimiteAporteTests
{
    [Theory]
    [InlineData(450, 400, false, 50)]
    [InlineData(400, 400, false, 0)]
    [InlineData(399.99, 400, false, 0)]
    [InlineData(400.01, 400, false, 0.01)]
    [InlineData(5000, 400, true, 0)]
    [InlineData(5000, 0, false, 0)]
    public void Excedente_e_o_que_passa_do_limite(double cota, double limite, bool administrador, double esperado)
    {
        Assert.Equal((decimal)esperado, LimiteAporte.Excedente((decimal)cota, (decimal)limite, administrador));
    }

    [Fact]
    public void Concurso_lista_quem_passa_do_limite_contando_o_saldo_em_conta_e_isenta_o_administrador()
    {
        var concurso = new Concurso
        {
            Participantes =
            {
                new ParticipanteConcurso { Nome = "Bruno Teste", Apostado = 350m, SaldoEmConta = 100m },
                new ParticipanteConcurso { Nome = "Ana Exemplo", Apostado = 420m },
                new ParticipanteConcurso { Nome = "Carla Modelo", Apostado = 300m, SaldoEmConta = 100m },
                new ParticipanteConcurso { Nome = "Davi Avulso", Apostado = 900m, Administrador = true }
            }
        };

        var acima = concurso.AcimaDoLimite(400m);

        Assert.Equal(new[] { "Ana Exemplo", "Bruno Teste" }, acima.Select(p => p.Nome));
        Assert.Equal(new[] { 20m, 50m }, acima.Select(p => p.Excedente(400m)));
        Assert.Empty(concurso.AcimaDoLimite(0m));

        // Só avisa: o total e a divisão do prêmio não mudam.
        Assert.Equal(2170m, concurso.TotalArrecadado);
    }
}

/// <summary>Marcação do cadastro do administrador, isento do limite de aporte.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class LimiteAporteRepositorioTests
{
    private readonly PostgresFixture _banco;

    public LimiteAporteRepositorioTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    private T Concursos<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db));
    }

    private void Concursos(Action<ConcursoRepository> acao) => Concursos(r => { acao(r); return 0; });

    private T Participantes<T>(Func<ParticipanteRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ParticipanteRepository(db));
    }

    private void NovoConcurso(string id, DateOnly data) => Concursos(r => r.Salvar(new Concurso
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        DataSorteio = data,
        ValorPorJogo = 6m
    }));

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    private int Id(string nome) => Participantes(r => r.Listar()).Single(p => p.Nome == nome).Id;

    private AlteracaoEntidade[] Registros(AcaoAdmin acao)
    {
        using var db = _banco.CriarContexto();
        return db.Alteracoes.AsNoTracking().Where(a => a.Acao == acao).OrderBy(a => a.Id).ToArray();
    }

    [Fact]
    public void Marcar_o_administrador_isenta_do_limite_sem_mudar_valores_e_fica_no_registro()
    {
        NovoConcurso("mega", new DateOnly(2026, 12, 31));
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 300m, 1), Pix("Ana Exemplo", 150m, 2), Pix("Bruno Teste", 50m, 3) }));
        Assert.Equal(new[] { "Ana Exemplo" }, Concursos(r => r.Obter("mega")).AcimaDoLimite(400m).Select(p => p.Nome));
        var ana = Id("Ana Exemplo");

        Assert.True(Participantes(r => r.DefinirAdministrador(ana, true)));
        Assert.False(Participantes(r => r.DefinirAdministrador(ana, true)));

        var concurso = Concursos(r => r.Obter("mega"));
        Assert.True(concurso.Participantes.Single(p => p.Nome == "Ana Exemplo").Administrador);
        Assert.False(concurso.Participantes.Single(p => p.Nome == "Bruno Teste").Administrador);
        Assert.Empty(concurso.AcimaDoLimite(400m));
        Assert.Equal(450m, concurso.Participantes.Single(p => p.Nome == "Ana Exemplo").Cota);
        Assert.True(Participantes(r => r.Obter(ana)).Administrador);
        Assert.Equal(new[] { "ana exemplo" }, Concursos(r => r.NomesDeAdministradores(new[] { "ANA EXEMPLO", "Bruno Teste", "Ninguém" })));
        Assert.Equal(new[] { "bruno teste" }, Concursos(r => r.NomesCadastrados(new[] { "Bruno Teste", "Ninguém" })));

        Assert.True(Participantes(r => r.DefinirAdministrador(ana, false)));
        Assert.Equal(new[] { "Ana Exemplo" }, Concursos(r => r.Obter("mega")).AcimaDoLimite(400m).Select(p => p.Nome));

        // Marcar e desmarcar ficam no registro de alterações; repetir a mesma marcação, não.
        var registros = Registros(AcaoAdmin.DefinirAdministrador);
        Assert.Equal(2, registros.Length);
        Assert.All(registros, r => Assert.Equal("Ana Exemplo", r.Participante));
        Assert.StartsWith("Marcado como administrador", registros[0].Detalhe);
        Assert.StartsWith("Desmarcado como administrador", registros[1].Detalhe);
    }

    [Fact]
    public void Marcar_participante_que_nao_existe_e_recusado()
    {
        Assert.Throws<InvalidOperationException>(() => Participantes(r => r.DefinirAdministrador(999_999, true)));
        Assert.Empty(Registros(AcaoAdmin.DefinirAdministrador));
    }

    [Fact]
    public void Unificar_leva_a_marcacao_de_administrador_para_o_cadastro_que_fica()
    {
        NovoConcurso("antigo", new DateOnly(2026, 11, 1));
        NovoConcurso("novo", new DateOnly(2026, 12, 1));
        Concursos(r => r.ImportarPix("antigo", new[] { Pix("Ana Exemplo da Sil", 10m, 1) }));
        Concursos(r => r.ImportarPix("novo", new[] { Pix("Ana Exemplo da Silva", 500m, 2) }));
        var cortado = Id("Ana Exemplo da Sil");
        var completo = Id("Ana Exemplo da Silva");
        Participantes(r => r.DefinirAdministrador(cortado, true));

        Participantes(r => r.Unificar(completo, new[] { cortado }));

        Assert.True(Participantes(r => r.Obter(completo)).Administrador);
        Assert.Empty(Concursos(r => r.Obter("novo")).AcimaDoLimite(400m));
        Assert.EndsWith("e a marcação de administrador (isento do limite de aporte)", Registros(AcaoAdmin.UnificarParticipantes).Single().Detalhe);
    }

    [Fact]
    public void Saldos_para_o_concurso_trazem_a_marcacao_de_administrador()
    {
        NovoConcurso("mega", new DateOnly(2026, 12, 1));
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 10m, 2) }));
        var ana = Id("Ana Exemplo");
        var bruno = Id("Bruno Teste");

        using (var db = _banco.CriarContexto())
        {
            var carteiras = new CarteiraRepository(db);
            carteiras.LancarManual(ana, new DateTime(2026, 12, 2, 10, 0, 0), "Prêmio de outro bolão", 500m);
            carteiras.LancarManual(bruno, new DateTime(2026, 12, 2, 10, 1, 0), "Troco", 450m);
        }

        NovoConcurso("seguinte", new DateOnly(2026, 12, 31));
        Participantes(r => r.DefinirAdministrador(ana, true));

        using (var db = _banco.CriarContexto())
        {
            var saldos = new CarteiraRepository(db).ListarSaldosParaConcurso("seguinte");
            Assert.True(saldos.Single(s => s.ParticipanteId == ana).Administrador);
            Assert.False(saldos.Single(s => s.ParticipanteId == bruno).Administrador);
        }
    }
}
