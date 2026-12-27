using System;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BolaoVille.Tests;

/// <summary>Aceite das regras: prova de quem aceitou qual versão e quando.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class AceiteRegrasRepositoryTests
{
    private readonly PostgresFixture _banco;

    public AceiteRegrasRepositoryTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    private T Aceites<T>(Func<AceiteRegrasRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new AceiteRegrasRepository(db));
    }

    [Fact]
    public void Registra_nome_versao_atual_e_momento_do_aceite()
    {
        var momento = new DateTime(2026, 12, 27, 15, 30, 0, DateTimeKind.Utc);

        var aceite = Aceites(r => r.Registrar("  Ana   Exemplo ", momento));

        Assert.Equal("Ana Exemplo", aceite.Nome);
        Assert.Equal(VersaoRegras.Atual, aceite.Versao);
        Assert.True(aceite.VersaoAtual);
        Assert.Equal(momento, aceite.AceitoEm);

        using var db = _banco.CriarContexto();
        var gravado = db.AceitesRegras.AsNoTracking().Single();
        Assert.Equal("ana exemplo", gravado.NomeNormalizado);
        Assert.True(gravado.DeclarouMaioridade);
        Assert.Equal(momento, Aceites(r => r.Listar()).Single().AceitoEm);
    }

    [Fact]
    public void Ultimo_aceite_de_cada_nome_e_o_mais_recente()
    {
        Aceites(r => r.Registrar("Ana Exemplo", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        Aceites(r => r.Registrar("Bruno Teste", new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)));
        var recente = Aceites(r => r.Registrar("ANA EXEMPLO", new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)));

        var ultimos = Aceites(r => r.UltimoPorNome());

        Assert.Equal(2, ultimos.Count);
        Assert.Equal(recente.Id, ultimos[NomeParticipante.Normalizar("Ana Exemplo")].Id);
        Assert.Equal(new[] { "ANA EXEMPLO", "Bruno Teste", "Ana Exemplo" }, Aceites(r => r.Listar()).Select(a => a.Nome));
    }

    [Fact]
    public void Exclui_a_pedido_do_titular()
    {
        var aceite = Aceites(r => r.Registrar("Ana Exemplo", DateTime.UtcNow));

        Assert.True(Aceites(r => r.Excluir(aceite.Id)));
        Assert.False(Aceites(r => r.Excluir(aceite.Id)));
        Assert.Empty(Aceites(r => r.Listar()));

        // A exclusão fica no registro de alterações, sem o nome de quem pediu.
        using var db = _banco.CriarContexto();
        var registro = db.Alteracoes.AsNoTracking().Single();
        Assert.Equal(AcaoAdmin.ExcluirAceite, registro.Acao);
        Assert.Null(registro.Participante);
        Assert.DoesNotContain("Ana", registro.Detalhe);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" a  b ")]
    [InlineData("Ana\0Exemplo")]
    [InlineData("Ana\u200BExemplo")]
    public void Nome_vazio_curto_ou_com_caractere_invalido_e_recusado(string nome)
    {
        Assert.Throws<ArgumentException>(() => Aceites(r => r.Registrar(nome, DateTime.UtcNow)));
    }

    [Fact]
    public void Nome_longo_demais_e_recusado()
    {
        Assert.Throws<ArgumentException>(() => Aceites(r => r.Registrar(new string('a', NomeParticipante.TamanhoMaximo + 1), DateTime.UtcNow)));
    }

    [Fact]
    public void Migracao_apaga_o_historico_do_jogo_dos_animais_e_mantem_as_outras_modalidades()
    {
        using var db = _banco.CriarContexto();
        var migrador = db.GetService<IMigrator>();

        // Volta para antes da limpeza, grava sorteios como o banco antigo tinha e aplica de novo.
        migrador.Migrate("20261227175705_AceitesRegras");
        db.Database.ExecuteSqlRaw("""
            INSERT INTO sorteios (loteria, sequencia, extracao, dezenas, criado_em)
            VALUES ('JogoDosAnimais', 1, 1, ARRAY[6,0,6,0], now()),
                   ('MegaSena', 1, 1, ARRAY[1,2,3,4,5,6], now());
            """);
        migrador.Migrate();

        Assert.Equal(new[] { "MegaSena" },
            db.Database.SqlQueryRaw<string>("SELECT loteria AS \"Value\" FROM sorteios").ToArray());
    }
}
