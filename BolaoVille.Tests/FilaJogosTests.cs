using System;
using System.IO;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BolaoVille.Tests;

/// <summary>
/// Fila de jogos para pagamento: jogos enviados pela geração ficam "não pagos"
/// até virem num comprovante da Caixa enviado no concurso.
/// </summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class FilaJogosTests
{
    private readonly PostgresFixture _banco;

    public FilaJogosTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    /// <summary>Cada operação usa um contexto novo, como acontece em cada requisição.</summary>
    private T Executar<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db));
    }

    private void Executar(Action<ConcursoRepository> acao) => Executar(r => { acao(r); return 0; });

    private void Criar(string id, TipoConcurso loteria = TipoConcurso.MegaSena,
        SituacaoConcurso situacao = SituacaoConcurso.Arrecadando, DateOnly? data = null) =>
        Executar(r => r.Salvar(new Concurso
        {
            Id = id,
            Titulo = "Concurso " + id,
            Loteria = loteria,
            Situacao = situacao,
            DataSorteio = data,
            ValorPorJogo = 6m
        }));

    private static MemoryStream Pdf() => new("%PDF-1.4 conteudo de teste"u8.ToArray());

    private Concurso Ler(string id) => Executar(r => r.Obter(id));

    [Fact]
    public void Fila_ordena_as_dezenas_e_ignora_jogos_repetidos()
    {
        Criar("mega");

        var primeiro = Executar(r => r.AdicionarNaFila("mega", new[] { "6,5,4,3,2,1", "1,2,3,4,5,6", "10,20,30,40,50,60" }));
        var segundo = Executar(r => r.AdicionarNaFila("mega", new[] { "60,50,40,30,20,10", "7,8,9,10,11,12" }));

        Assert.Equal(new ResultadoFila(2, 1, 0), primeiro);
        Assert.Equal(new ResultadoFila(1, 1, 0), segundo);

        var fila = Ler("mega").Fila;
        Assert.Equal(new[] { "1,2,3,4,5,6", "10,20,30,40,50,60", "7,8,9,10,11,12" }, fila.Select(f => f.Dezenas));
        Assert.All(fila, f => Assert.False(f.Pago));
        Assert.Empty(Ler("mega").Jogos);   // a fila não entra nos jogos realizados
    }

    [Fact]
    public void Jogos_de_envios_anteriores_pagos_ou_nao_nao_se_repetem()
    {
        Criar("mega");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6", "7,8,9,10,11,12" }));
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));

        // Nova geração repete um jogo pago, um não pago (em outra ordem) e traz um novo.
        var resultado = Executar(r => r.AdicionarNaFila("mega", new[] { "6,5,4,3,2,1", "12,11,10,9,8,7", "13,14,15,16,17,18" }));

        Assert.Equal(new ResultadoFila(1, 2, 0), resultado);
        Assert.Equal(new[] { "1,2,3,4,5,6", "7,8,9,10,11,12", "13,14,15,16,17,18" }, Ler("mega").Fila.Select(f => f.Dezenas));
    }

    [Fact]
    public void Banco_nao_aceita_o_mesmo_jogo_duas_vezes_na_fila_do_concurso()
    {
        Criar("mega");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6" }));

        using var db = _banco.CriarContexto();
        var concursoId = db.Concursos.Single(c => c.Slug == "mega").Id;
        db.JogosFila.Add(new JogoFilaEntidade
        {
            ConcursoId = concursoId,
            Ordem = 2,
            Dezenas = new[] { 1, 2, 3, 4, 5, 6 },
            CriadoEm = DateTime.UtcNow
        });

        var erro = Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(erro.InnerException).SqlState);
    }

    [Fact]
    public void Comprovante_marca_como_pagos_os_jogos_da_fila_com_as_mesmas_dezenas()
    {
        Criar("mega");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6", "7,8,9,10,11,12", "13,14,15,16,17,18" }));

        var comprovante = Executar(r => r.AdicionarComprovante("mega", "compra.pdf", Pdf(), "111",
            new[] { "1,2,3,4,5,6", "13,14,15,16,17,18", "21,22,23,24,25,26" }));

        Assert.Equal(2, comprovante.JogosDaFilaPagos);

        var fila = Ler("mega").Fila;
        Assert.Equal(new[] { true, false, true }, fila.Select(f => f.Pago));
        Assert.Equal("compra.pdf", fila[0].Comprovante);
        Assert.Null(fila[1].Comprovante);
    }

    [Fact]
    public void Jogo_enviado_depois_do_comprovante_ja_entra_pago()
    {
        Criar("mega");
        Executar(r => r.AdicionarComprovante("mega", "compra.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));

        var resultado = Executar(r => r.AdicionarNaFila("mega", new[] { "6,5,4,3,2,1", "7,8,9,10,11,12" }));

        Assert.Equal(new ResultadoFila(2, 0, 1), resultado);
        Assert.Equal(new[] { true, false }, Ler("mega").Fila.Select(f => f.Pago));
    }

    [Fact]
    public void Cada_jogo_do_comprovante_paga_um_so_jogo_da_fila()
    {
        Criar("mega");
        Criar("outra");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6" }));
        Executar(r => r.AdicionarNaFila("outra", new[] { "1,2,3,4,5,6" }));

        // O comprovante de outro concurso não paga a fila deste.
        Executar(r => r.AdicionarComprovante("outra", "outra.pdf", Pdf(), "999", new[] { "1,2,3,4,5,6" }));
        Assert.False(Ler("mega").Fila.Single().Pago);
        Assert.True(Ler("outra").Fila.Single().Pago);

        var a = Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));
        var b = Executar(r => r.AdicionarComprovante("mega", "b.pdf", Pdf(), "222", new[] { "1,2,3,4,5,6" }));

        Assert.Equal(1, a.JogosDaFilaPagos);
        Assert.Equal(0, b.JogosDaFilaPagos);
        Assert.Equal("a.pdf", Ler("mega").Fila.Single().Comprovante);
    }

    [Fact]
    public void Remover_o_comprovante_devolve_o_jogo_a_nao_pago_salvo_se_outro_comprovante_tem_o_jogo()
    {
        Criar("mega");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6", "7,8,9,10,11,12" }));
        var a = Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6", "7,8,9,10,11,12" }));
        var b = Executar(r => r.AdicionarComprovante("mega", "b.pdf", Pdf(), "222", new[] { "1,2,3,4,5,6" }));

        Executar(r => r.ExcluirComprovante("mega", a.Arquivo));

        var fila = Ler("mega").Fila;
        Assert.True(fila[0].Pago);
        Assert.Equal("b.pdf", fila[0].Comprovante);
        Assert.False(fila[1].Pago);

        Executar(r => r.ExcluirComprovante("mega", b.Arquivo));

        Assert.All(Ler("mega").Fila, f => Assert.False(f.Pago));
        Assert.Equal(2, Ler("mega").Fila.Count);
    }

    [Fact]
    public void Jogos_digitados_sem_comprovante_nao_pagam_a_fila()
    {
        Criar("mega");

        using (var db = _banco.CriarContexto())
        {
            var concursoId = db.Concursos.Single(c => c.Slug == "mega").Id;
            db.Jogos.Add(new JogoEntidade { ConcursoId = concursoId, Ordem = 1, Dezenas = new[] { 1, 2, 3, 4, 5, 6 } });
            db.SaveChanges();
        }

        var resultado = Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6" }));

        Assert.Equal(0, resultado.JaPagos);
        Assert.False(Ler("mega").Fila.Single().Pago);
    }

    [Fact]
    public void So_jogos_nao_pagos_saem_da_fila()
    {
        Criar("mega");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6", "7,8,9,10,11,12", "13,14,15,16,17,18" }));
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));
        var fila = Ler("mega").Fila;

        Assert.False(Executar(r => r.RemoverDaFila("mega", fila[0].Id)));      // pago
        Assert.False(Executar(r => r.RemoverDaFila("outro", fila[1].Id)));     // outro concurso
        Assert.True(Executar(r => r.RemoverDaFila("mega", fila[1].Id)));
        Assert.Equal(1, Executar(r => r.RemoverNaoPagosDaFila("mega")));

        Assert.Equal(new[] { "1,2,3,4,5,6" }, Ler("mega").Fila.Select(f => f.Dezenas));
    }

    [Fact]
    public void Concursos_em_aberto_sao_da_modalidade_e_nao_encerrados()
    {
        Criar("mega-antiga", data: new DateOnly(2026, 12, 1));
        Criar("mega-nova", situacao: SituacaoConcurso.Apostado, data: new DateOnly(2026, 12, 20));
        Criar("mega-encerrada", situacao: SituacaoConcurso.Encerrado, data: new DateOnly(2026, 12, 5));
        Criar("quina", TipoConcurso.Quina);

        var abertos = Executar(r => r.ListarEmAberto(TipoConcurso.MegaSena));

        Assert.Equal(new[] { "mega-nova", "mega-antiga" }, abertos.Select(c => c.Id));
        Assert.Equal(SituacaoConcurso.Apostado, abertos[0].Situacao);
    }

    [Fact]
    public void Excluir_o_concurso_remove_a_fila()
    {
        Criar("mega");
        Executar(r => r.AdicionarNaFila("mega", new[] { "1,2,3,4,5,6" }));
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));

        Executar(r => r.Excluir("mega"));

        using var db = _banco.CriarContexto();
        Assert.Equal(0, db.JogosFila.Count());
    }
}
