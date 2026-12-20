using System;
using System.Linq;
using System.Threading;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;

namespace BolaoVille.Tests;

/// <summary>
/// Caminho do dinheiro nos testes de integração: o PIX do extrato entra na
/// carteira (criando o participante) e o participante é vinculado ao concurso
/// com o saldo. Também monta concursos anteriores à carteira, como a migração
/// os deixou (PIX importados no próprio concurso).
/// </summary>
internal static class Apoio
{
    private static int _sequencia;

    /// <summary>PIX do extrato de 27/11/2026, às 13h e o minuto informado.</summary>
    public static PixParaImportar Pix(string nome, decimal valor, int minuto, string? doc = null) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), doc ?? $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    /// <summary>PIX com data e documento que não se repetem (nenhum outro teste usa outubro).</summary>
    public static PixParaImportar PixUnico(string nome, decimal valor)
    {
        var n = Interlocked.Increment(ref _sequencia);
        return new(new DateTime(2026, 10, 1).AddMinutes(n), $"U{n}", "CRED PIX CHAVE", nome, nome, valor);
    }

    public static ResultadoImportacaoPix ImportarPix(this PostgresFixture banco, params PixParaImportar[] pix)
    {
        using var db = banco.CriarContexto();
        return new CarteiraRepository(db).ImportarPix(pix);
    }

    /// <summary>
    /// Vincula ao concurso o valor de cada participante (pelo nome), a partir do
    /// que ele já tem no concurso, como a tela "Vincular participantes" faz.
    /// </summary>
    public static ResultadoVinculacao Vincular(this PostgresFixture banco, string concursoId, params (string Nome, decimal Valor)[] valores)
    {
        var pedidos = banco.Pedidos(concursoId, valores);
        using var db = banco.CriarContexto();
        return new ConcursoRepository(db).VincularParticipantes(concursoId, pedidos);
    }

    /// <summary>O que a tela "Vincular participantes" envia: o valor de cada um e o que ele tem agora no concurso.</summary>
    public static ValorParaVincular[] Pedidos(this PostgresFixture banco, string concursoId, params (string Nome, decimal Valor)[] valores)
    {
        using var db = banco.CriarContexto();
        var concurso = db.Concursos.Single(c => c.Slug == concursoId).Id;

        return valores.Select(v =>
        {
            var participante = ParticipanteId(db, v.Nome);
            var aposta = db.Apostas.SingleOrDefault(a => a.ConcursoId == concurso && a.ParticipanteId == participante);
            return new ValorParaVincular(participante, v.Valor, aposta?.ValorApostado ?? 0);
        }).ToArray();
    }

    /// <summary>Os PIX entram na carteira e o mesmo valor de cada participante é vinculado ao concurso.</summary>
    public static void Entrar(this PostgresFixture banco, string concursoId, params PixParaImportar[] pix)
    {
        banco.ImportarPix(pix);
        banco.Vincular(concursoId, pix
            .GroupBy(p => ConcursoRepository.NormalizarNome(p.Participante))
            .Select(g => (g.Key, g.Sum(p => p.Valor)))
            .ToArray());
    }

    /// <summary>Um PIX do participante entra na carteira e vai todo para o concurso.</summary>
    public static void Entrar(this PostgresFixture banco, string concursoId, string nome, decimal valor) =>
        banco.Entrar(concursoId, PixUnico(nome, valor));

    public static int ParticipanteId(this PostgresFixture banco, string nome)
    {
        using var db = banco.CriarContexto();
        return ParticipanteId(db, nome);
    }

    private static int ParticipanteId(BolaoDbContext db, string nome)
    {
        var normalizado = ConcursoRepository.NormalizarNome(nome);
        return db.Participantes.Single(p => p.NomeNormalizado == normalizado).Id;
    }

    // Concursos anteriores à carteira ------------------------------------------

    /// <summary>Marca o concurso (já salvo) como anterior à carteira: os valores dele não passam pelas carteiras.</summary>
    public static void TornarAnteriorACarteira(this PostgresFixture banco, string concursoId)
    {
        using var db = banco.CriarContexto();
        db.Concursos.Single(c => c.Slug == concursoId).LancaNaCarteira = false;
        db.SaveChanges();
    }

    /// <summary>
    /// Participante de um concurso anterior à carteira, como a migração deixou:
    /// PIX importados no próprio concurso, sem lançamentos na carteira. O valor
    /// apostado é o PIX mais <paramref name="alemDoPix"/> (o antigo avulso ou saldo em conta).
    /// </summary>
    public static void IncluirNoAntigo(this PostgresFixture banco, string concursoId, string nome, decimal pix,
        decimal alemDoPix = 0m, string? nomeNoExtrato = null)
    {
        using var db = banco.CriarContexto();
        var concurso = db.Concursos.Single(c => c.Slug == concursoId);

        if (concurso.LancaNaCarteira)
        {
            throw new InvalidOperationException("Use TornarAnteriorACarteira antes: concursos da carteira recebem o valor pela vinculação.");
        }

        var normalizado = ConcursoRepository.NormalizarNome(nome);
        var participante = db.Participantes.SingleOrDefault(p => p.NomeNormalizado == normalizado);

        if (participante == null)
        {
            participante = new ParticipanteEntidade { Nome = nome, NomeNormalizado = normalizado, CriadoEm = DateTime.UtcNow };
            db.Participantes.Add(participante);
        }

        if (pix > 0)
        {
            var n = Interlocked.Increment(ref _sequencia);
            db.PixRecebidos.Add(new PixRecebidoEntidade
            {
                Concurso = concurso,
                Participante = participante,
                DataHora = new DateTime(2026, 9, 1).AddMinutes(n),
                Documento = $"A{n}",
                Historico = "CRED PIX CHAVE",
                NomeExtrato = nomeNoExtrato ?? nome,
                Valor = pix,
                ImportadoEm = DateTime.UtcNow
            });
        }

        var aposta = db.Apostas.SingleOrDefault(a => a.ConcursoId == concurso.Id && a.ParticipanteId == participante.Id);

        if (aposta == null)
        {
            aposta = new ApostaEntidade { Concurso = concurso, Participante = participante };
            db.Apostas.Add(aposta);
        }

        aposta.ValorApostado += pix + alemDoPix;
        db.SaveChanges();
    }
}
