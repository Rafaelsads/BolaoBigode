using System;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BolaoVille.Tests;

/// <summary>
/// Migrações PixNaCarteira e ValorApostado com os dados de produção: os PIX e os
/// valores avulsos dos concursos da carteira passam a ser só entradas na
/// carteira, e cada participante fica com um só valor apostado em cada concurso
/// (o saldo em conta somado a ele), sem mudar saldos nem rateios.
/// </summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public sealed class MigracaoPixNaCarteiraTests : IDisposable
{
    /// <summary>A migração anterior à PixNaCarteira.</summary>
    private const string Anterior = "20261219105528_FundoDeReservaNaCarteira";

    private readonly string _conexao;

    public MigracaoPixNaCarteiraTests(PostgresFixture banco)
    {
        // Um banco só deste teste: o dos outros já está na última migração.
        _conexao = new NpgsqlConnectionStringBuilder(banco.Conexao)
        {
            Database = "bolao_migracao_" + Guid.NewGuid().ToString("N")[..12]
        }.ConnectionString;
    }

    public void Dispose()
    {
        using var db = Contexto();
        db.Database.EnsureDeleted();
    }

    private BolaoDbContext Contexto() => new(new DbContextOptionsBuilder<BolaoDbContext>()
        .UseNpgsql(_conexao)
        .UseSnakeCaseNamingConvention()
        .Options);

    private static ConcursoEntidade Concurso(string slug, string titulo, bool lancaNaCarteira) => new()
    {
        Slug = slug,
        Titulo = titulo,
        Loteria = TipoConcurso.MegaSena,
        Situacao = SituacaoConcurso.Arrecadando,
        ValorPorJogo = 6m,
        PercentualAdministrador = 5m,
        PercentualReserva = 10m,
        LancaNaCarteira = lancaNaCarteira,
        CriadoEm = DateTime.UtcNow,
        AtualizadoEm = DateTime.UtcNow
    };

    private static PixRecebidoEntidade Pix(ConcursoEntidade concurso, ParticipanteEntidade participante, string documento, decimal valor) => new()
    {
        Concurso = concurso,
        Participante = participante,
        DataHora = new DateTime(2026, 11, 27, 13, 0, 0).AddMinutes(int.Parse(documento[^2..])),
        Documento = documento,
        Historico = "CRED PIX CHAVE",
        NomeExtrato = participante.Nome,
        Valor = valor,
        ImportadoEm = DateTime.UtcNow
    };

    [Fact]
    public void Pix_e_avulso_passam_para_a_carteira_e_o_saldo_em_conta_entra_no_valor_apostado_sem_mudar_saldos_nem_rateio()
    {
        using (var db = Contexto())
        {
            db.GetService<IMigrator>().Migrate(Anterior);
        }

        // Como o site gravava antes: PIX importados no concurso, valor avulso e saldo em conta.
        using (var db = Contexto())
        {
            var agora = DateTime.UtcNow;
            var ana = new ParticipanteEntidade { Nome = "Ana Exemplo", NomeNormalizado = "ana exemplo", CriadoEm = agora };
            var bruno = new ParticipanteEntidade { Nome = "Bruno Teste", NomeNormalizado = "bruno teste", CriadoEm = agora };
            var mega = Concurso("mega", "Mega da Virada", lancaNaCarteira: true);
            var antigo = Concurso("antigo", "Quina Antiga", lancaNaCarteira: false);
            var pixAna = Pix(mega, ana, "270001", 20m);
            var pixBruno = Pix(mega, bruno, "270002", 6m);

            db.AddRange(ana, bruno, mega, antigo, pixAna, pixBruno, Pix(antigo, bruno, "270003", 7m));
            db.LancamentosCarteira.AddRange(
                new LancamentoCarteiraEntidade
                {
                    Participante = ana, Concurso = mega, Pix = pixAna, Tipo = TipoLancamento.PixRecebido, Data = pixAna.DataHora,
                    Descricao = "PIX recebido · CRED PIX CHAVE · doc. 270001", Valor = 20m, CriadoEm = agora
                },
                new LancamentoCarteiraEntidade
                {
                    Participante = ana, Concurso = mega, Tipo = TipoLancamento.DepositoAvulso, Data = new DateTime(2026, 11, 28, 9, 0, 0),
                    Descricao = "Valor avulso", Valor = 5m, CriadoEm = agora
                },
                new LancamentoCarteiraEntidade
                {
                    Participante = ana, Tipo = TipoLancamento.Credito, Data = new DateTime(2026, 11, 20, 9, 0, 0),
                    Descricao = "Prêmio de outro bolão", Valor = 3m, CriadoEm = agora
                },
                new LancamentoCarteiraEntidade
                {
                    Participante = ana, Concurso = mega, Tipo = TipoLancamento.ApostaConcurso, Data = new DateTime(2026, 11, 28, 9, 0, 0),
                    Descricao = "Aposta no concurso (inclui R$ 3,00 do saldo em conta)", Valor = -28m, CriadoEm = agora
                },
                new LancamentoCarteiraEntidade
                {
                    Participante = bruno, Concurso = mega, Pix = pixBruno, Tipo = TipoLancamento.PixRecebido, Data = pixBruno.DataHora,
                    Descricao = "PIX recebido · CRED PIX CHAVE · doc. 270002", Valor = 6m, CriadoEm = agora
                },
                new LancamentoCarteiraEntidade
                {
                    Participante = bruno, Concurso = mega, Tipo = TipoLancamento.ApostaConcurso, Data = pixBruno.DataHora,
                    Descricao = "Aposta no concurso", Valor = -6m, CriadoEm = agora
                });
            db.SaveChanges();

            // As apostas com as colunas da época (a entidade de hoje só tem o valor apostado).
            // O valor já incluía o avulso; o saldo em conta ficava à parte.
            db.Database.ExecuteSql($"""
                INSERT INTO apostas (concurso_id, participante_id, valor, valor_avulso, saldo_em_conta)
                VALUES ({mega.Id}, {ana.Id}, 25, 5, 3), ({mega.Id}, {bruno.Id}, 6, 0, 0), ({antigo.Id}, {bruno.Id}, 10, 3, 0)
                """);
        }

        using (var db = Contexto())
        {
            db.Database.Migrate();
        }

        using (var db = Contexto())
        {
            // Os PIX do concurso da carteira ficam só na carteira; os do concurso antigo, com ele.
            Assert.All(db.PixRecebidos.Where(p => p.Documento != "270003"), p => Assert.Null(p.ConcursoId));
            Assert.NotNull(db.PixRecebidos.Single(p => p.Documento == "270003").ConcursoId);

            var lancamentos = db.LancamentosCarteira.Include(l => l.Concurso).Include(l => l.Participante).ToList();
            Assert.All(lancamentos.Where(l => l.Tipo == TipoLancamento.PixRecebido), l => Assert.Null(l.ConcursoId));

            var avulso = lancamentos.Single(l => l.Tipo == TipoLancamento.DepositoAvulso);
            Assert.Null(avulso.ConcursoId);
            Assert.Equal("Valor avulso · informado em Mega da Virada", avulso.Descricao);

            // As apostas continuam com o mesmo valor: os saldos não mudam.
            Assert.All(lancamentos.Where(l => l.Tipo == TipoLancamento.ApostaConcurso), l => Assert.Equal("mega", l.Concurso.Slug));
            Assert.All(lancamentos.Where(l => l.Tipo == TipoLancamento.ApostaConcurso), l => Assert.Equal(CarteiraRepository.DescricaoAposta, l.Descricao));
            Assert.Equal(0m, lancamentos.Where(l => l.Participante.NomeNormalizado == "ana exemplo").Sum(l => l.Valor));
            Assert.Equal(0m, lancamentos.Where(l => l.Participante.NomeNormalizado == "bruno teste").Sum(l => l.Valor));

            // Um valor só por participante: o saldo em conta entra nele; o avulso já estava.
            var apostas = db.Apostas.Include(a => a.Concurso).Include(a => a.Participante).ToList();
            Assert.Equal(28m, apostas.Single(a => a.Concurso.Slug == "mega" && a.Participante.Nome == "Ana Exemplo").ValorApostado);
            Assert.Equal(6m, apostas.Single(a => a.Concurso.Slug == "mega" && a.Participante.Nome == "Bruno Teste").ValorApostado);
            Assert.Equal(10m, apostas.Single(a => a.Concurso.Slug == "antigo").ValorApostado);
        }

        // Pelo site: o rateio é o mesmo e o concurso aceita novas vinculações.
        using (var db = Contexto())
        {
            var mega = new ConcursoRepository(db).Obter("mega");
            var ana = mega.Participantes.Single(p => p.Nome == "Ana Exemplo");
            Assert.Equal(28m, ana.ValorApostado);
            Assert.Equal(34m, mega.TotalArrecadado);
            Assert.Empty(mega.Pix);

            var antigo = new ConcursoRepository(db).Obter("antigo");
            Assert.Equal(10m, antigo.Participantes.Single().ValorApostado);
            Assert.Equal(7m, antigo.Pix.Single().Valor);

            var extrato = new CarteiraRepository(db).ObterExtrato(db.Participantes.Single(p => p.NomeNormalizado == "ana exemplo").Id);
            Assert.True(extrato.Lancamentos.Single(l => l.Tipo == TipoLancamento.PixRecebido).PixExcluivel);
            Assert.Equal(0m, extrato.Saldo);
        }

        using (var db = Contexto())
        {
            var anaId = db.Participantes.Single(p => p.NomeNormalizado == "ana exemplo").Id;
            new CarteiraRepository(db).LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Crédito", 10m);
        }

        using (var db = Contexto())
        {
            var anaId = db.Participantes.Single(p => p.NomeNormalizado == "ana exemplo").Id;
            new ConcursoRepository(db).VincularParticipantes("mega", new[] { new ValorParaVincular(anaId, 10m, 28m) });
        }

        using (var db = Contexto())
        {
            var aposta = db.LancamentosCarteira.Single(l => l.Tipo == TipoLancamento.ApostaConcurso && l.Participante.NomeNormalizado == "ana exemplo");
            Assert.Equal(-38m, aposta.Valor);
            Assert.Equal(38m, new ConcursoRepository(db).Obter("mega").Participantes.Single(p => p.Nome == "Ana Exemplo").ValorApostado);
        }
    }
}
