using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using static BolaoVille.Tests.Apoio;

namespace BolaoVille.Tests;

/// <summary>
/// Carteira dos participantes: PIX do extrato (entradas), vinculação aos
/// concursos (saídas), prêmios e lançamentos manuais.
/// </summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class CarteiraRepositoryTests
{
    private readonly PostgresFixture _banco;

    public CarteiraRepositoryTests(PostgresFixture banco)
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

    private T Carteiras<T>(Func<CarteiraRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new CarteiraRepository(db));
    }

    private void Carteiras(Action<CarteiraRepository> acao) => Carteiras(r => { acao(r); return 0; });

    private void NovoConcurso(string id, SituacaoConcurso situacao = SituacaoConcurso.Arrecadando) => Concursos(r => r.Salvar(new Concurso
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        ValorPorJogo = 6m,
        Situacao = situacao
    }));

    private ExtratoCarteira Extrato(string nome) =>
        Carteiras(r => r.ObterExtrato(r.ListarSaldos().Single(s => s.Nome == nome).ParticipanteId));

    private decimal Saldo(string nome) => Carteiras(r => r.ObterSaldo(_banco.ParticipanteId(nome)));

    private decimal NoConcurso(string id, string nome) =>
        Concursos(r => r.Obter(id)).Participantes.SingleOrDefault(p => p.Nome == nome)?.ValorApostado ?? 0m;

    // PIX do extrato ---------------------------------------------------------

    [Fact]
    public void Importar_pix_cria_o_participante_e_credita_a_carteira()
    {
        var resultado = _banco.ImportarPix(Pix("Ana Exemplo", 10m, 1), Pix("Ana Exemplo", 15m, 2), Pix("Bruno Teste", 20m, 3));

        Assert.Equal(new ResultadoImportacaoPix(3, 0, 45m), resultado);

        var ana = Extrato("Ana Exemplo");
        Assert.Equal(new[] { (TipoLancamento.PixRecebido, 10m), (TipoLancamento.PixRecebido, 15m) }, ana.Lancamentos.Select(l => (l.Tipo, l.Valor)));
        Assert.All(ana.Lancamentos, l => Assert.Null(l.ConcursoId));
        Assert.All(ana.Lancamentos, l => Assert.True(l.PixExcluivel));
        Assert.Equal("PIX recebido · CRED PIX CHAVE · doc. 270001", ana.Lancamentos[0].Descricao);
        Assert.Equal(new DateTime(2026, 11, 27, 13, 1, 0), ana.Lancamentos[0].Data);
        Assert.Equal(25m, ana.Saldo);
        Assert.Equal(20m, Saldo("Bruno Teste"));

        using var db = _banco.CriarContexto();
        Assert.Equal(2, db.Participantes.Count());
        Assert.All(db.PixRecebidos, p => Assert.Null(p.ConcursoId));
    }

    [Fact]
    public void Reimportar_o_mesmo_extrato_ignora_os_pix_ja_importados()
    {
        var primeira = _banco.ImportarPix(Pix("Renato Exemplo", 10m, 1), Pix("Renato Exemplo", 10m, 2), Pix("Carla Modelo", 25m, 3));

        // Mesmo extrato enviado de novo, com um PIX novo (e uma linha repetida no próprio envio).
        var segunda = _banco.ImportarPix(Pix("Renato Exemplo", 10m, 1), Pix("Diego Ficticio", 15m, 4), Pix("Diego Ficticio", 15m, 4));

        Assert.Equal(new ResultadoImportacaoPix(3, 0, 45m), primeira);
        Assert.Equal(new ResultadoImportacaoPix(1, 2, 15m), segunda);
        Assert.Equal(20m, Saldo("Renato Exemplo"));
        Assert.Equal(15m, Saldo("Diego Ficticio"));
        Assert.Equal(new ResultadoImportacaoPix(0, 0, 0m), _banco.ImportarPix());
    }

    [Fact]
    public void Mesmo_participante_com_outra_grafia_recebe_na_mesma_carteira()
    {
        _banco.ImportarPix(Pix("Ana Exemplo", 30m, 1));
        _banco.ImportarPix(Pix("ANA  EXEMPLO", 20m, 2), Pix("Ána Exemplo", 5m, 3));

        using var db = _banco.CriarContexto();
        var ana = Assert.Single(db.Participantes.ToList());
        Assert.Equal("Ána Exemplo", ana.Nome);   // a grafia mais recente passa a ser a exibida
        Assert.Equal(55m, Carteiras(r => r.ObterSaldo(ana.Id)));
    }

    [Fact]
    public void Pix_ja_importado_informa_a_carteira_ou_o_concurso_anterior_a_carteira()
    {
        _banco.ImportarPix(Pix("Ana Exemplo", 30m, 1));
        NovoConcurso("antigo");
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Bruno Teste", 12m);

        PixRecebidoEntidade antigo;
        using (var db = _banco.CriarContexto())
        {
            antigo = db.PixRecebidos.AsNoTracking().Single(p => p.ConcursoId != null);
        }

        var ja = Carteiras(r => r.PixJaImportados(new[]
        {
            Pix("Ana Exemplo", 30m, 1),
            Pix("Ana Exemplo", 30m, 2),
            new PixParaImportar(antigo.DataHora, antigo.Documento, antigo.Historico, antigo.NomeExtrato, "Bruno Teste", 12m)
        }));

        Assert.Equal(new[] { "na carteira de Ana Exemplo", null, "em Concurso antigo" }, ja);
    }

    [Fact]
    public void Pix_com_valor_corrigido_na_revisao_nao_e_importado_de_novo()
    {
        // O OCR leu 80,00; o administrador corrigiu para 50,00 e importou.
        _banco.ImportarPix(Pix("Ana Exemplo", 50m, 1));

        // O mesmo extrato lido de novo traz o valor errado do OCR: é o mesmo lançamento.
        Assert.Equal(new[] { "na carteira de Ana Exemplo" }, Carteiras(r => r.PixJaImportados(new[] { Pix("Ana Exemplo", 80m, 1) })));
        Assert.Equal(new ResultadoImportacaoPix(0, 1, 0m), _banco.ImportarPix(Pix("Ana Exemplo", 80m, 1)));
        Assert.Equal(50m, Saldo("Ana Exemplo"));
    }

    [Fact]
    public void Dois_pix_no_mesmo_segundo_sao_reconhecidos_cada_um_pelo_valor()
    {
        // O nº do documento do extrato é dia/hora/minuto: dois PIX no mesmo segundo têm a mesma chave.
        _banco.ImportarPix(Pix("Ana Exemplo", 10m, 1));

        var ja = Carteiras(r => r.PixJaImportados(new[] { Pix("Bruno Teste", 25m, 1), Pix("Ana Exemplo", 10m, 1) }));
        Assert.Equal(new[] { null, "na carteira de Ana Exemplo" }, ja);

        _banco.ImportarPix(Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 25m, 1));
        Assert.Equal(10m, Saldo("Ana Exemplo"));
        Assert.Equal(25m, Saldo("Bruno Teste"));
    }

    [Fact]
    public void Pix_sem_hora_do_ofx_ou_csv_reconhece_o_importado_pelo_pdf()
    {
        // O PDF traz a hora; o OFX/CSV do mesmo extrato, às vezes, só o dia.
        _banco.ImportarPix(new PixParaImportar(new DateTime(2026, 11, 27, 11, 30, 48), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m));

        var ja = Carteiras(r => r.PixJaImportados(new[]
        {
            new PixParaImportar(new DateTime(2026, 11, 27), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),
            new PixParaImportar(new DateTime(2026, 11, 27), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),  // só um foi gravado
            new PixParaImportar(new DateTime(2026, 11, 27), "271131", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),  // outro documento
            new PixParaImportar(new DateTime(2026, 11, 28), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),  // outro dia
            new PixParaImportar(new DateTime(2026, 11, 27, 9, 0, 0), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m)  // os dois com hora, diferentes
        }));

        Assert.Equal(new[] { "na carteira de Ana Exemplo", null, null, null, null }, ja);
        Assert.Empty(Carteiras(r => r.PixJaImportados(Array.Empty<PixParaImportar>())));
    }

    [Fact]
    public void Reconhece_o_participante_pelo_nome_cortado_do_extrato_e_pelos_pix_anteriores()
    {
        _banco.ImportarPix(PixUnico("Ana Exemplo da Silva", 10m), PixUnico("Ana Paula", 10m));
        // PIX com o nome do extrato atribuído, na revisão, a outro nome.
        _banco.ImportarPix(new PixParaImportar(new DateTime(2026, 11, 27, 13, 5, 0), "270005", "CRED PIX CHAVE", "Bruno T Souza", "Bruno Teste", 5m));

        var reconhecidos = Carteiras(r => r.ReconhecerParticipantes(new[] { "Ana Exemplo da Sil", "Bruno T Souza", "ANA PAULA", "Ana", "Carla Nova" }));

        Assert.Equal("Ana Exemplo da Silva", reconhecidos["Ana Exemplo da Sil"]);   // a Caixa corta em 18 letras
        Assert.Equal("Bruno Teste", reconhecidos["Bruno T Souza"]);                 // como na importação anterior
        Assert.Equal("Ana Paula", reconhecidos["ANA PAULA"]);
        Assert.Null(reconhecidos["Ana"]);                                            // nome curto não é cortado
        Assert.Null(reconhecidos["Carla Nova"]);

        Assert.Equal(new HashSet<string> { "ana paula", "bruno teste" },
            Carteiras(r => r.NomesCadastrados(new[] { "Ana Paula", "BRUNO TESTE", "Carla Nova" })).ToHashSet());
    }

    [Fact]
    public void Excluir_pix_tira_a_entrada_da_carteira_se_ele_ainda_nao_foi_usado()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 30m, 1), Pix("Ana Exemplo", 20m, 2), Pix("Bruno Teste", 5m, 3));
        var anaId = _banco.ParticipanteId("Ana Exemplo");
        var brunoId = _banco.ParticipanteId("Bruno Teste");
        var pix = Extrato("Ana Exemplo").Lancamentos.Select(l => l.PixId!.Value).ToList();

        // De outro participante, não.
        Assert.False(Carteiras(r => r.ExcluirPix(brunoId, pix[0])));

        _banco.Vincular("mega", ("Ana Exemplo", 25m));   // sobram 25 na carteira

        // O de 30 já foi usado: a carteira ficaria negativa.
        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.ExcluirPix(anaId, pix[0])));
        Assert.Contains("negativa", erro.Message);

        Assert.True(Carteiras(r => r.ExcluirPix(anaId, pix[1])));
        Assert.False(Carteiras(r => r.ExcluirPix(anaId, pix[1])));

        var ana = Extrato("Ana Exemplo");
        Assert.Equal(new[] { 30m, -25m }, ana.Lancamentos.Select(l => l.Valor));
        Assert.Equal(5m, ana.Saldo);

        using var db = _banco.CriarContexto();
        Assert.Equal(2, db.PixRecebidos.Count());
    }

    [Fact]
    public void Pix_de_concurso_anterior_a_carteira_nao_e_excluido_pela_carteira()
    {
        NovoConcurso("antigo");
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Ana Exemplo", 10m);

        var pixId = Concursos(r => r.Obter("antigo")).Pix.Single().Id;

        Assert.False(Carteiras(r => r.ExcluirPix(_banco.ParticipanteId("Ana Exemplo"), pixId)));
        Assert.Single(Concursos(r => r.Obter("antigo")).Pix);
    }

    // Vinculação aos concursos -------------------------------------------------

    [Fact]
    public void Lista_para_vincular_so_quem_tem_saldo_positivo_por_nome()
    {
        NovoConcurso("mega");
        NovoConcurso("outro");
        _banco.ImportarPix(PixUnico("Bruno Teste", 10m), PixUnico("Érica Modelo", 8m), PixUnico("ana exemplo", 5m),
            PixUnico("Carla Zerada", 10m), PixUnico("Diego Negativo", 1m));
        _banco.Vincular("mega", ("Ana Exemplo", 2m));
        _banco.Vincular("outro", ("Carla Zerada", 10m), ("Diego Negativo", 4m));

        using (var db = _banco.CriarContexto())
        {
            db.Participantes.Single(p => p.NomeNormalizado == "bruno teste").Administrador = true;
            db.SaveChanges();
        }

        var lista = Carteiras(r => r.ListarParaVincular("mega"));

        Assert.Equal(new[] { "ana exemplo", "Bruno Teste", "Érica Modelo" }, lista.Select(p => p.Nome));
        Assert.Equal(new[] { 3m, 10m, 8m }, lista.Select(p => p.Saldo));
        Assert.Equal(new[] { 2m, 0m, 0m }, lista.Select(p => p.NoConcurso));
        Assert.Equal(new[] { 3m, 10m, 8m }, lista.Select(p => p.ValorSugerido));
        Assert.Equal(new[] { false, true, false }, lista.Select(p => p.Administrador));
        Assert.Empty(Carteiras(r => r.ListarParaVincular("nao-existe")));
    }

    [Fact]
    public void Valor_sugerido_nunca_e_negativo()
    {
        Assert.Equal(0m, new ParticipanteParaVincular(1, "Ana", -5m, 0m).ValorSugerido);
        Assert.Equal(7.5m, new ParticipanteParaVincular(1, "Ana", 7.5m, 0m).ValorSugerido);
    }

    [Fact]
    public void Vincular_lanca_a_aposta_como_saida_e_soma_ao_que_ja_esta_no_concurso()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 50m, 1), Pix("Bruno Teste", 30m, 2));

        var resultado = _banco.Vincular("mega", ("Ana Exemplo", 20m), ("Bruno Teste", 30m));

        Assert.Equal(2, resultado.Participantes);
        Assert.Equal(50m, resultado.Total);
        Assert.Empty(resultado.Negativos);

        var ana = Extrato("Ana Exemplo");
        Assert.Equal(new[] { (TipoLancamento.PixRecebido, 50m), (TipoLancamento.ApostaConcurso, -20m) }, ana.Lancamentos.Select(l => (l.Tipo, l.Valor)));
        Assert.Equal("mega", ana.Lancamentos[1].ConcursoId);
        Assert.Equal(CarteiraRepository.DescricaoAposta, ana.Lancamentos[1].Descricao);
        Assert.Equal(30m, ana.Saldo);
        Assert.Equal(0m, Saldo("Bruno Teste"));

        // Vincular de novo soma: uma saída só por concurso, com o total.
        _banco.Vincular("mega", ("Ana Exemplo", 10m));

        ana = Extrato("Ana Exemplo");
        Assert.Equal(-30m, ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Valor);
        Assert.Equal(20m, ana.Saldo);

        var concurso = Concursos(r => r.Obter("mega"));
        Assert.Equal(60m, concurso.TotalArrecadado);
        Assert.Equal(30m, concurso.Participantes.Single(p => p.Nome == "Ana Exemplo").ValorApostado);
        Assert.Empty(concurso.Pix);   // os PIX ficam na carteira

        var lista = Carteiras(r => r.ListarParaVincular("mega"));
        Assert.Equal((20m, 30m), (lista.Single().Saldo, lista.Single().NoConcurso));   // Bruno, sem saldo, fica fora
    }

    [Fact]
    public void Vincular_alem_do_saldo_deixa_a_carteira_negativa_e_informa_quem_ficou()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2));

        var resultado = _banco.Vincular("mega", ("Bruno Teste", 30m), ("Ana Exemplo", 25m));

        Assert.Equal(55m, resultado.Total);
        Assert.Equal(new[] { ("Ana Exemplo", -15m) }, resultado.Negativos);
        Assert.Equal(-15m, Saldo("Ana Exemplo"));
        Assert.Equal(25m, NoConcurso("mega", "Ana Exemplo"));
        Assert.DoesNotContain(Carteiras(r => r.ListarParaVincular("mega")), p => p.Nome == "Ana Exemplo");
    }

    [Fact]
    public void Vincular_ignora_valores_zero_e_recusa_quando_nao_sobra_nenhum()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2));
        var anaId = _banco.ParticipanteId("Ana Exemplo");
        var brunoId = _banco.ParticipanteId("Bruno Teste");

        var resultado = Concursos(r => r.VincularParticipantes("mega", new[]
        {
            new ValorParaVincular(anaId, 0m, 0m),
            new ValorParaVincular(brunoId, 12m, 0m)
        }));

        Assert.Equal((1, 12m), (resultado.Participantes, resultado.Total));
        Assert.Equal("Bruno Teste", Concursos(r => r.Obter("mega")).Participantes.Single().Nome);

        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.VincularParticipantes("mega", new[] { new ValorParaVincular(anaId, 0m, 0m) })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.VincularParticipantes("mega", Array.Empty<ValorParaVincular>())));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.VincularParticipantes("mega", new[] { new ValorParaVincular(anaId + brunoId + 999, 5m, 0m) })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.VincularParticipantes("nao-existe", new[] { new ValorParaVincular(anaId, 5m, 0m) })));
    }

    [Fact]
    public void Vincular_com_a_tela_desatualizada_nao_vincula_ninguem()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 50m, 1), Pix("Bruno Teste", 50m, 2));
        var anaId = _banco.ParticipanteId("Ana Exemplo");
        var brunoId = _banco.ParticipanteId("Bruno Teste");

        // A mesma tela enviada duas vezes (duplo clique, outra aba): a segunda debitaria em dobro.
        var tela = new[] { new ValorParaVincular(anaId, 10m, 0m), new ValorParaVincular(brunoId, 20m, 0m) };
        Concursos(r => r.VincularParticipantes("mega", tela));

        var erro = Assert.Throws<InvalidOperationException>(() => Concursos(r => r.VincularParticipantes("mega", tela)));
        Assert.Contains($"Ana Exemplo já tem {RegistroDeAlteracoes.Reais(10m)} neste concurso", erro.Message);

        // Um só desatualizado barra todos.
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.VincularParticipantes("mega", new[]
        {
            new ValorParaVincular(brunoId, 5m, 20m),
            new ValorParaVincular(anaId, 5m, 0m)
        })));

        Assert.Equal(10m, NoConcurso("mega", "Ana Exemplo"));
        Assert.Equal(20m, NoConcurso("mega", "Bruno Teste"));
        Assert.Equal(30m, Saldo("Bruno Teste"));
    }

    [Fact]
    public void Vincular_recusa_concurso_encerrado_anterior_a_carteira_ou_com_premio_pago()
    {
        NovoConcurso("encerrado", SituacaoConcurso.Encerrado);
        NovoConcurso("antigo");
        _banco.TornarAnteriorACarteira("antigo");
        NovoConcurso("pago");
        _banco.Entrar("pago", "Ana Exemplo", 10m);
        Carteiras(r => r.LancarPremios("pago", new Dictionary<string, decimal> { ["Ana Exemplo"] = 4m }, null));
        _banco.ImportarPix(PixUnico("Ana Exemplo", 20m));

        Assert.Contains("encerrado", Assert.Throws<InvalidOperationException>(() => _banco.Vincular("encerrado", ("Ana Exemplo", 5m))).Message);
        Assert.Contains("anterior à carteira", Assert.Throws<InvalidOperationException>(() => _banco.Vincular("antigo", ("Ana Exemplo", 5m))).Message);
        Assert.Contains("já foi lançado", Assert.Throws<InvalidOperationException>(() => _banco.Vincular("pago", ("Ana Exemplo", 5m))).Message);

        Assert.Equal(24m, Saldo("Ana Exemplo"));
        Assert.Equal(10m, NoConcurso("pago", "Ana Exemplo"));
    }

    [Fact]
    public void Alterar_o_valor_no_concurso_acerta_a_saida_da_carteira()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 50m, 1));
        _banco.Vincular("mega", ("Ana Exemplo", 30m));

        Concursos(r => r.AlterarValorParticipante("mega", "ana exemplo", 45m));
        Assert.Equal(45m, NoConcurso("mega", "Ana Exemplo"));
        Assert.Equal(5m, Saldo("Ana Exemplo"));

        Concursos(r => r.AlterarValorParticipante("mega", "Ana Exemplo", 10m));
        Assert.Equal(40m, Saldo("Ana Exemplo"));
        Assert.Equal(-10m, Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Valor);

        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.AlterarValorParticipante("mega", "Ana Exemplo", 0m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.AlterarValorParticipante("mega", "Ana Exemplo", -1m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.AlterarValorParticipante("mega", "Pessoa de Fora", 5m)));
        Assert.Equal(10m, NoConcurso("mega", "Ana Exemplo"));
    }

    [Fact]
    public void Remover_participante_devolve_o_valor_para_a_carteira()
    {
        NovoConcurso("mega");
        _banco.Entrar("mega", Pix("Ana Exemplo", 30m, 1), Pix("Bruno Teste", 20m, 2));

        Concursos(r => r.RemoverParticipante("mega", "Ana Exemplo"));

        Assert.Equal("Bruno Teste", Concursos(r => r.Obter("mega")).Participantes.Single().Nome);
        var ana = Extrato("Ana Exemplo");
        Assert.Equal(TipoLancamento.PixRecebido, ana.Lancamentos.Single().Tipo);   // o PIX continua na carteira
        Assert.Equal(30m, ana.Saldo);

        // Remover quem não está no concurso não muda nada.
        Concursos(r => r.RemoverParticipante("mega", "Ana Exemplo"));
        Concursos(r => r.RemoverParticipante("mega", "Ninguém"));
        Assert.Equal(30m, Saldo("Ana Exemplo"));
    }

    [Fact]
    public void Excluir_concurso_devolve_os_valores_e_mantem_pix_e_lancamentos_manuais()
    {
        NovoConcurso("primeiro");
        NovoConcurso("segundo");
        _banco.Entrar("primeiro", Pix("Ana Exemplo", 10m, 1));
        _banco.Entrar("segundo", Pix("Ana Exemplo", 20m, 2));
        var anaId = _banco.ParticipanteId("Ana Exemplo");
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Sobra em dinheiro", 7m));

        Concursos(r => r.Excluir("primeiro"));

        var ana = Extrato("Ana Exemplo");
        Assert.Equal("segundo", ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).ConcursoId);
        Assert.Equal(2, ana.Lancamentos.Count(l => l.Tipo == TipoLancamento.PixRecebido));
        Assert.Equal(17m, ana.Saldo);
    }

    // Lançamentos manuais --------------------------------------------------------

    [Fact]
    public void Lancamentos_manuais_somam_no_saldo_e_so_eles_podem_ser_excluidos()
    {
        NovoConcurso("mega");
        _banco.Entrar("mega", Pix("Ana Exemplo", 10m, 1));
        var anaId = Carteiras(r => r.ListarSaldos().Single().ParticipanteId);

        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Crédito de teste", 50m));
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 2, 10, 0, 0), "  ", -20m));

        var saldo = Carteiras(r => r.ListarSaldos()).Single();
        Assert.Equal(60m, saldo.Entradas);
        Assert.Equal(30m, saldo.Saidas);
        Assert.Equal(30m, saldo.Saldo);
        Assert.Equal(4, saldo.QuantidadeLancamentos);

        var ana = Extrato("Ana Exemplo");
        var debito = ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.Debito);
        Assert.Equal("Débito manual", debito.Descricao);

        var pix = ana.Lancamentos.First(l => l.Tipo == TipoLancamento.PixRecebido);
        Assert.False(Carteiras(r => r.ExcluirManual(anaId, pix.Id)));
        Assert.True(Carteiras(r => r.ExcluirManual(anaId, debito.Id)));
        Assert.Equal(50m, Extrato("Ana Exemplo").Saldo);

        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.LancarManual(anaId, DateTime.Now, "zero", 0m)));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.LancarManual(anaId + 999, DateTime.Now, "x", 1m)));
    }

    [Fact]
    public void Nao_exclui_credito_manual_ja_usado()
    {
        NovoConcurso("mega");
        _banco.ImportarPix(Pix("Ana Exemplo", 5m, 1));
        var anaId = _banco.ParticipanteId("Ana Exemplo");
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Crédito", 20m));
        var credito = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Manual);
        _banco.Vincular("mega", ("Ana Exemplo", 20m));

        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.ExcluirManual(anaId, credito.Id)));
        Assert.Equal(5m, Carteiras(r => r.ObterSaldo(anaId)));

        // Débito pode ser excluído sempre (só aumenta o saldo).
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 2, 10, 0, 0), "Débito", -5m));
        var debito = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.Debito);
        Assert.True(Carteiras(r => r.ExcluirManual(anaId, debito.Id)));
        Assert.Equal(5m, Carteiras(r => r.ObterSaldo(anaId)));
    }

    // Concursos anteriores à carteira ---------------------------------------------

    [Fact]
    public void Concurso_novo_lanca_na_carteira()
    {
        NovoConcurso("mega");

        Assert.True(Concursos(r => r.Obter("mega")).LancaNaCarteira);
    }

    [Fact]
    public void Concurso_anterior_a_carteira_fica_como_estava_e_nao_gera_lancamentos()
    {
        NovoConcurso("antigo");
        NovoConcurso("atual");
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Ana Exemplo", 10m, alemDoPix: 5m);
        _banco.IncluirNoAntigo("antigo", "Bruno Teste", 7m);
        _banco.Entrar("atual", Pix("Ana Exemplo", 20m, 2));

        var antigo = Concursos(r => r.Obter("antigo"));
        Assert.False(antigo.LancaNaCarteira);
        Assert.Equal(22m, antigo.TotalArrecadado);
        var ana = antigo.Participantes.Single(p => p.Nome == "Ana Exemplo");
        Assert.Equal(15m, ana.ValorApostado);
        Assert.Equal(10m, antigo.Pix.Where(p => p.Participante == "Ana Exemplo").Sum(p => p.Valor));
        Assert.All(Extrato("Ana Exemplo").Lancamentos.Where(l => l.ConcursoId != null), l => Assert.Equal("atual", l.ConcursoId));
        Assert.Equal(0m, Saldo("Ana Exemplo"));

        // Os valores não mudam mais; remover tira o participante com os PIX dele, sem passar pela carteira.
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.AlterarValorParticipante("antigo", "Ana Exemplo", 30m)));
        Concursos(r => r.RemoverParticipante("antigo", "Ana Exemplo"));

        antigo = Concursos(r => r.Obter("antigo"));
        Assert.Equal("Bruno Teste", antigo.Participantes.Single().Nome);
        Assert.Equal("Bruno Teste", antigo.Pix.Single().Participante);
        Assert.Equal(0m, Saldo("Ana Exemplo"));
        Assert.DoesNotContain(Carteiras(r => r.ListarSaldos()), s => s.Nome == "Bruno Teste");
    }

    // Prêmio -----------------------------------------------------------------------

    [Fact]
    public void Pagamento_do_premio_credita_cada_participante_ligado_ao_concurso()
    {
        NovoConcurso("quina");
        _banco.Entrar("quina", Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2));

        var pagamento = Carteiras(r => r.LancarPremios("quina",
            new Dictionary<string, decimal> { ["ana exemplo"] = 21.25m, ["Bruno Teste"] = 63.75m, ["Carla Modelo"] = 0m },
            "Rateio do prêmio de R$ 100,00"));

        Assert.Equal(2, pagamento.Participantes);
        Assert.Equal(85m, pagamento.Total);
        Assert.Equal(pagamento, Carteiras(r => r.ObterPagamentoPremio("quina")));

        var premio = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.PremioConcurso);
        Assert.Equal(21.25m, premio.Valor);
        Assert.Equal("quina", premio.ConcursoId);
        Assert.Equal("Concurso quina", premio.ConcursoTitulo);
        Assert.Equal("Rateio do prêmio de R$ 100,00", premio.Descricao);
        Assert.True(premio.Premio);
        Assert.False(premio.Manual);
        Assert.Equal(21.25m, Extrato("Ana Exemplo").Saldo);

        // Com o prêmio pago, o rateio fica travado: vincular mais mudaria a parte de cada um.
        Assert.Throws<InvalidOperationException>(() => _banco.Vincular("quina", ("Ana Exemplo", 5m)));
        Assert.Equal(21.25m, Extrato("Ana Exemplo").Lancamentos.Single(l => l.Premio).Valor);
        Assert.Equal(40m, Concursos(r => r.Obter("quina")).TotalArrecadado);

        // Não paga duas vezes, nem pelo excluir de lançamento manual.
        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 1m }, null)));
        var anaId = Extrato("Ana Exemplo").ParticipanteId;
        Assert.False(Carteiras(r => r.ExcluirManual(anaId, premio.Id)));
    }

    [Fact]
    public void Desfazer_o_pagamento_tira_o_premio_de_todas_as_carteiras_e_permite_lancar_de_novo()
    {
        NovoConcurso("quina");
        NovoConcurso("outro");
        _banco.Entrar("quina", Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2));
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 5m, ["Bruno Teste"] = 15m }, null));
        Carteiras(r => r.LancarPremios("outro", new Dictionary<string, decimal> { ["Ana Exemplo"] = 2m }, null));

        Assert.Equal(2, Carteiras(r => r.DesfazerPremios("quina")));

        Assert.Null(Carteiras(r => r.ObterPagamentoPremio("quina")));
        Assert.Equal("outro", Extrato("Ana Exemplo").Lancamentos.Single(l => l.Premio).ConcursoId);
        Assert.DoesNotContain(Extrato("Bruno Teste").Lancamentos, l => l.Premio);
        Assert.Equal(0, Carteiras(r => r.DesfazerPremios("quina")));

        var novo = Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 6m }, null));
        Assert.Equal(6m, novo.Total);
        Assert.Equal("Prêmio do concurso Concurso quina", Extrato("Ana Exemplo").Lancamentos.Single(l => l.Premio && l.ConcursoId == "quina").Descricao);
    }

    [Fact]
    public void Creditos_do_participante_trazem_premio_e_fundo_de_reserva_de_cada_concurso()
    {
        NovoConcurso("quina");
        NovoConcurso("outro");
        NovoConcurso("sem-premio");
        _banco.Entrar("quina", Pix("José Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2));
        _banco.Entrar("outro", Pix("José Exemplo", 5m, 3));
        _banco.Entrar("sem-premio", Pix("José Exemplo", 6m, 4));
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["José Exemplo"] = 5m, ["Bruno Teste"] = 15m }, null));
        Carteiras(r => r.LancarPremios("outro", new Dictionary<string, decimal> { ["José Exemplo"] = 2.25m }, null));
        Carteiras(r => r.DistribuirReserva("quina",
            new Dictionary<string, decimal> { ["José Exemplo"] = 1.5m, ["Bruno Teste"] = 4.5m }, 6m, 0m, null));

        var creditos = Carteiras(r => r.ObterCreditosDoParticipante("  jose   EXEMPLO "));

        // Só os créditos dos concursos: as entradas dos PIX e as apostas ficam de fora.
        Assert.Equal(new[] { "outro", "quina" }, creditos.Keys.OrderBy(k => k));
        Assert.Equal(new CreditoDoParticipante(5m, 1.5m), creditos["quina"]);
        Assert.Equal(new CreditoDoParticipante(2.25m, 0m), creditos["outro"]);
        Assert.Empty(Carteiras(r => r.ObterCreditosDoParticipante("Ninguém Aqui")));
        Assert.Empty(Carteiras(r => r.ObterCreditosDoParticipante(" ")));
    }

    [Fact]
    public void Pagamento_do_premio_vale_tambem_para_concurso_anterior_a_carteira()
    {
        NovoConcurso("antigo");
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Ana Exemplo", 10m);

        Carteiras(r => r.LancarPremios("antigo", new Dictionary<string, decimal> { ["Ana Exemplo"] = 12.5m }, null));

        var ana = Extrato("Ana Exemplo");
        Assert.Equal(TipoLancamento.PremioConcurso, ana.Lancamentos.Single().Tipo);
        Assert.Equal(12.5m, ana.Saldo);
    }

    [Fact]
    public void Pagamento_do_premio_rejeita_concurso_inexistente_ou_sem_valores()
    {
        NovoConcurso("quina");

        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("nao-existe", new Dictionary<string, decimal> { ["Ana Exemplo"] = 1m }, null)));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 0m }, null)));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("quina", new Dictionary<string, decimal> { ["Pessoa Inexistente"] = 1m }, null)));
        Assert.Null(Carteiras(r => r.ObterPagamentoPremio("quina")));
    }

    [Fact]
    public void Extrato_de_participante_inexistente_e_nulo()
    {
        Assert.Null(Carteiras(r => r.ObterExtrato(12345)));
    }

    [Fact]
    public void Premio_pago_trava_o_que_define_o_rateio_ate_desfazer_o_pagamento()
    {
        NovoConcurso("quina");
        _banco.Entrar("quina", Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2));
        _banco.ImportarPix(Pix("Carla Modelo", 8m, 3));
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 5m, ["Bruno Teste"] = 15m }, null));

        Assert.Throws<InvalidOperationException>(() => _banco.Vincular("quina", ("Carla Modelo", 3m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.AlterarValorParticipante("quina", "Ana Exemplo", 3m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.RemoverParticipante("quina", "Ana Exemplo")));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.DefinirPremiosFaixa("quina", new Dictionary<int, decimal> { [2] = 3m })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.Excluir("quina")));
        Assert.Throws<InvalidOperationException>(() => Concursos(r =>
        {
            var concurso = r.Obter("quina");
            concurso.Premio = 999m;
            r.Salvar(concurso);
        }));

        // O que não muda a divisão continua livre.
        Concursos(r =>
        {
            var concurso = r.Obter("quina");
            concurso.Titulo = "Quina de São João";
            r.Salvar(concurso);
        });

        var lido = Concursos(r => r.Obter("quina"));
        Assert.Equal("Quina de São João", lido.Titulo);
        Assert.Equal(40m, lido.TotalArrecadado);
        Assert.Equal(2, lido.Participantes.Count);
        Assert.Equal(20m, Carteiras(r => r.ObterPagamentoPremio("quina")).Total);

        // Desfeito o pagamento, as alterações voltam a valer.
        Carteiras(r => r.DesfazerPremios("quina"));
        _banco.Vincular("quina", ("Carla Modelo", 3m));
        Concursos(r => r.AlterarValorParticipante("quina", "Ana Exemplo", 13m));
        Assert.Equal(46m, Concursos(r => r.Obter("quina")).TotalArrecadado);
    }

    [Fact]
    public void Nao_desfaz_premio_ja_usado_em_outro_concurso()
    {
        NovoConcurso("quina");
        NovoConcurso("seguinte");
        _banco.Entrar("quina", Pix("Ana Exemplo", 10m, 1));
        var anaId = _banco.ParticipanteId("Ana Exemplo");
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 12m }, null));

        // O prêmio é vinculado ao concurso seguinte.
        _banco.Vincular("seguinte", ("Ana Exemplo", 12m));
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(anaId)));

        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DesfazerPremios("quina")));
        Assert.Contains("Ana Exemplo", erro.Message);
        Assert.NotNull(Carteiras(r => r.ObterPagamentoPremio("quina")));

        // Tirando a Ana do concurso seguinte, o valor volta e o pagamento pode ser desfeito.
        Concursos(r => r.RemoverParticipante("seguinte", "Ana Exemplo"));
        Assert.Equal(1, Carteiras(r => r.DesfazerPremios("quina")));
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(anaId)));
    }
}
