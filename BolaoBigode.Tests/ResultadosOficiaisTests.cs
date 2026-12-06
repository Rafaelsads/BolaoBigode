using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BolaoBigode.Data;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Resultados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BolaoBigode.Tests;

/// <summary>Gera um .xlsx mínimo no formato do asloterias.com.br.</summary>
internal static class PlanilhaAsLoterias
{
    public static MemoryStream Criar(IEnumerable<(int Concurso, object Data, int[] Bolas)> linhas, int bolas = 6)
    {
        var strings = new List<string>();
        int S(string t)
        {
            strings.Add(t);
            return strings.Count - 1;
        }

        string Col(int i) => ((char)('A' + i)).ToString();
        var xml = new StringBuilder("<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        xml.Append($"<row r=\"1\"><c r=\"A1\" t=\"s\"><v>{S("As Loterias - www.asloterias.com.br")}</v></c></row>");
        xml.Append($"<row r=\"7\"><c r=\"A7\" t=\"s\"><v>{S("Concurso")}</v></c><c r=\"B7\" t=\"s\"><v>{S("Data")}</v></c>");
        for (var b = 0; b < bolas; b++)
        {
            xml.Append($"<c r=\"{Col(2 + b)}7\" t=\"s\"><v>{S($"bola {b + 1}")}</v></c>");
        }

        xml.Append("</row>");
        var r = 8;
        foreach (var (concurso, data, valores) in linhas)
        {
            xml.Append($"<row r=\"{r}\"><c r=\"A{r}\"><v>{concurso}</v></c>");
            xml.Append(data is string texto ? $"<c r=\"B{r}\" t=\"s\"><v>{S(texto)}</v></c>" : $"<c r=\"B{r}\"><v>{data}</v></c>");
            for (var b = 0; b < valores.Length; b++)
            {
                xml.Append($"<c r=\"{Col(2 + b)}{r}\"><v>{valores[b]}</v></c>");
            }

            xml.Append("</row>");
            r++;
        }

        xml.Append("</sheetData></worksheet>");

        var saida = new MemoryStream();
        using (var zip = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Escrever(string nome, string conteudo)
            {
                using var w = new StreamWriter(zip.CreateEntry(nome).Open());
                w.Write(conteudo);
            }

            Escrever("xl/workbook.xml", "<?xml version=\"1.0\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"mega\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Escrever("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>");
            Escrever("xl/worksheets/sheet1.xml", xml.ToString());
            Escrever("xl/sharedStrings.xml", "<?xml version=\"1.0\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                                             string.Concat(strings.Select(t => $"<si><t>{t}</t></si>")) + "</sst>");
        }

        saida.Position = 0;
        return saida;
    }
}

public class PlanilhaResultadosReaderTests
{
    [Fact]
    public void Le_concursos_com_data_em_texto_ou_numero_e_mantem_a_ordem_do_sorteio()
    {
        using var xlsx = PlanilhaAsLoterias.Criar(new (int, object, int[])[]
        {
            (2, "14/03/1996", new[] { 60, 1, 30, 2, 3, 4 }),
            (1, 35135, new[] { 41, 5, 4, 52, 30, 33 })    // 11/03/1996 como número do Excel
        });

        var resultados = PlanilhaResultadosReader.Ler(xlsx, TipoConcurso.MegaSena);

        Assert.Equal(2, resultados.Count);
        Assert.Equal(new DateOnly(1996, 3, 14), resultados[0].Data);
        Assert.Equal(new DateOnly(1996, 3, 11), resultados[1].Data);
        Assert.Equal(new[] { 60, 1, 30, 2, 3, 4 }, resultados[0].Extracoes.Single());
    }

    [Fact]
    public void Recusa_planilha_de_outra_loteria()
    {
        using var xlsx = PlanilhaAsLoterias.Criar(new (int, object, int[])[] { (1, "01/01/2020", new[] { 1, 2, 3, 4, 5, 6 }) });

        var erro = Assert.Throws<InvalidOperationException>(() => PlanilhaResultadosReader.Ler(xlsx, TipoConcurso.LotoFacil));
        Assert.Contains("Lotofácil sorteia 15", erro.Message);
    }

    [Fact]
    public void Recusa_arquivo_que_nao_e_xlsx()
    {
        Assert.Throws<InvalidOperationException>(() =>
            PlanilhaResultadosReader.Ler(new MemoryStream("não é planilha"u8.ToArray()), TipoConcurso.MegaSena));
    }

    [Fact]
    public void Arquivo_real_confere_com_o_historico_txt()
    {
        // Arquivo do usuário (asloterias), fora do repositório: valida o alinhamento sequência = concurso.
        var caminho = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads",
            "mega_sena_asloterias_ate_concurso_3091_sorteio.xlsx");
        if (!File.Exists(caminho))
        {
            return;
        }

        using var arquivo = File.OpenRead(caminho);
        var oficiais = PlanilhaResultadosReader.Ler(arquivo, TipoConcurso.MegaSena).ToDictionary(r => r.Concurso);
        var txt = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "JogosAnteriores", "MegaSena.txt")).Where(l => l.Trim().Length > 0).ToList();

        for (var i = 0; i < txt.Count; i++)
        {
            var concurso = txt.Count - i;
            Assert.Equal(txt[i].Split(',').Select(int.Parse).OrderBy(n => n), oficiais[concurso].Extracoes[0].OrderBy(n => n));
        }
    }
}

[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class ImportacaoResultadosTests
{
    private readonly PostgresFixture _banco;

    public ImportacaoResultadosTests(PostgresFixture banco)
    {
        _banco = banco;
        using var db = _banco.CriarContexto();
        db.Database.ExecuteSqlRaw("TRUNCATE sorteios RESTART IDENTITY");
    }

    private T Executar<T>(Func<HistoricoSorteiosRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new HistoricoSorteiosRepository(db, new MemoryCache(new MemoryCacheOptions())));
    }

    private static ResultadoOficial R(int concurso, params int[] dezenas) =>
        new(concurso, new DateOnly(2020, 1, 1).AddDays(concurso), new[] { dezenas });

    [Fact]
    public void Arquivo_completo_substitui_o_historico_e_numera_os_concursos()
    {
        Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 10, 20, 30, 40, 50, 60 } }, null, null));

        var resumo = Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(1, 6, 5, 4, 3, 2, 1), R(2, 12, 11, 10, 9, 8, 7) }));

        Assert.True(resumo.Substituiu);
        Assert.Equal(1, resumo.Removidos);
        Assert.Equal(2, resumo.Inseridos);
        var c2 = Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 2));
        Assert.Equal(new[] { 12, 11, 10, 9, 8, 7 }, c2.Extracoes[0]);          // ordem do sorteio preservada
        Assert.Equal("7,8,9,10,11,12", c2.ResultadoOrdenado);
        Assert.Equal(new DateOnly(2020, 1, 3), c2.Data);
        Assert.Equal(new[] { "12,11,10,9,8,7", "6,5,4,3,2,1" }, Executar(r => r.ObterLinhas(TipoConcurso.MegaSena)));
    }

    [Fact]
    public void Arquivo_parcial_acrescenta_e_completa_os_existentes()
    {
        Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(1, 1, 2, 3, 4, 5, 6), R(2, 7, 8, 9, 10, 11, 12) }));

        var resumo = Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(2, 12, 11, 10, 9, 8, 7), R(3, 13, 14, 15, 16, 17, 18) }));

        Assert.False(resumo.Substituiu);
        Assert.Equal(1, resumo.Inseridos);
        Assert.Equal(1, resumo.Atualizados);
        Assert.Equal(3, Executar(r => r.Contar(TipoConcurso.MegaSena)));
        Assert.Equal(new[] { 12, 11, 10, 9, 8, 7 }, Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 2)).Extracoes[0]);
    }

    [Fact]
    public void Arquivo_parcial_com_concurso_divergente_e_recusado_sem_gravar_nada()
    {
        Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(1, 1, 2, 3, 4, 5, 6), R(2, 7, 8, 9, 10, 11, 12) }));

        Assert.Throws<InvalidOperationException>(() =>
            Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(2, 50, 51, 52, 53, 54, 55), R(3, 13, 14, 15, 16, 17, 18) })));

        Assert.Equal(2, Executar(r => r.Contar(TipoConcurso.MegaSena)));
    }

    [Fact]
    public void Lista_por_pagina_do_mais_recente_para_o_mais_antigo()
    {
        Executar(r => r.Importar(TipoConcurso.MegaSena, Enumerable.Range(1, 120).Select(c => R(c, 1, 2, 3, 4, 5, 6 + c % 50)).ToList()));

        var pagina2 = Executar(r => r.Listar(TipoConcurso.MegaSena, 2, 50));

        Assert.Equal(120, pagina2.Total);
        Assert.Equal(3, pagina2.TotalPaginas);
        Assert.Equal(70, pagina2.Itens[0].Numero);
        Assert.Equal(50, pagina2.Itens.Count);
    }

    [Fact]
    public void Incluir_com_numero_do_concurso_usa_a_posicao_dele_e_nao_duplica()
    {
        Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(1, 1, 2, 3, 4, 5, 6), R(2, 7, 8, 9, 10, 11, 12) }));

        Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 21, 22, 23, 24, 25, 26 } }, 3, new DateOnly(2020, 1, 4)));

        Assert.Equal("21,22,23,24,25,26", Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 3)).ResultadoOrdenado);
        Assert.Throws<InvalidOperationException>(() =>
            Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 31, 32, 33, 34, 35, 36 } }, 3, null)));
    }

    [Fact]
    public void Busca_varios_concursos_de_uma_vez_e_ignora_os_que_nao_estao_no_historico()
    {
        Executar(r => r.Importar(TipoConcurso.MegaSena, new[] { R(1, 1, 2, 3, 4, 5, 6), R(2, 7, 8, 9, 10, 11, 12), R(3, 18, 17, 16, 15, 14, 13) }));

        var encontrados = Executar(r => r.ObterConcursos(TipoConcurso.MegaSena, new[] { 1, 3, 3, 99 }));

        Assert.Equal(new[] { 1, 3 }, encontrados.Keys.OrderBy(n => n));
        Assert.Equal("13,14,15,16,17,18", encontrados[3].ResultadoOrdenado);
        Assert.Empty(Executar(r => r.ObterConcursos(TipoConcurso.LotoFacil, new[] { 1 })));
        Assert.Empty(Executar(r => r.ObterConcursos(TipoConcurso.MegaSena, Array.Empty<int>())));
    }

    [Fact]
    public void Busca_em_lote_acha_sorteio_sem_numero_pela_sequencia()
    {
        Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 60, 50, 40, 30, 20, 10 } }, null, null));

        var encontrados = Executar(r => r.ObterConcursos(TipoConcurso.MegaSena, new[] { 1 }));

        Assert.Equal("10,20,30,40,50,60", encontrados[1].ResultadoOrdenado);
        Assert.Equal("10,20,30,40,50,60", Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 1)).ResultadoOrdenado);
    }
}
