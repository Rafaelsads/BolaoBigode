using System;
using System.Linq;
using System.Text;
using BolaoVille.Services.Extrato;

namespace BolaoVille.Tests;

/// <summary>Extrato em OFX e CSV, com nomes e valores fictícios.</summary>
public class ExtratoArquivoParserTests
{
    private const string OfxSgml = """
        OFXHEADER:100
        DATA:OFXSGML
        VERSION:102
        CHARSET:1252

        <OFX>
        <BANKMSGSRSV1><STMTTRNRS><STMTRS>
        <BANKTRANLIST>
        <DTSTART>20261120
        <DTEND>20261127
        <STMTTRN>
        <TRNTYPE>CREDIT
        <DTPOSTED>20261127202747[-3:BRT]
        <TRNAMT>50.00
        <FITID>202611270001
        <CHECKNUM>272027
        <MEMO>CRED PIX CHAVE Ana Exemplo da Silva Costa
        <STMTTRN>
        <TRNTYPE>DEBIT
        <DTPOSTED>20261124
        <TRNAMT>-145.00
        <FITID>202611240001
        <MEMO>DEB PIX CHAVE Fulano De Tal
        </BANKTRANLIST>
        </STMTRS></STMTTRNRS></BANKMSGSRSV1>
        </OFX>
        """;

    private const string OfxXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <?OFX OFXHEADER="200" VERSION="211"?>
        <OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>
        <STMTTRN><TRNTYPE>CREDIT</TRNTYPE><DTPOSTED>20261125073313</DTPOSTED><TRNAMT>10,00</TRNAMT>
        <FITID>X1</FITID><NAME>Bruno Teste</NAME><MEMO>CRED PIX CHAVE</MEMO></STMTTRN>
        </BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>
        """;

    private const string CsvCaixa = """
        "Conta";"Data_Mov";"Nr_Doc";"Historico";"Valor";"Deb_Cred"
        "0000000000000";"20261127";"272027";"CRED PIX CHAVE Ana Exemplo da Silva Costa";"50.00";"C"
        "0000000000000";"20261124";"240934";"DEB PIX CHAVE Fulano De Tal";"145.00";"D"
        "0000000000000";"20261124";"000000";"SALDO DIA";"0.00";"C"
        """;

    [Fact]
    public void Detecta_o_formato_pelo_conteudo()
    {
        Assert.Equal(FormatoExtrato.Pdf, ExtratoArquivoParser.Detectar(Encoding.ASCII.GetBytes("%PDF-1.7 ..."), "extrato.ofx"));
        Assert.Equal(FormatoExtrato.Ofx, ExtratoArquivoParser.Detectar(Encoding.ASCII.GetBytes(OfxSgml), "extrato.txt"));
        Assert.Equal(FormatoExtrato.Ofx, ExtratoArquivoParser.Detectar(Encoding.ASCII.GetBytes(OfxXml), "x"));
        Assert.Equal(FormatoExtrato.Csv, ExtratoArquivoParser.Detectar(Encoding.ASCII.GetBytes(CsvCaixa), "Extrato.CSV"));
        Assert.Equal(FormatoExtrato.Desconhecido, ExtratoArquivoParser.Detectar(Encoding.ASCII.GetBytes(CsvCaixa), "foto.png"));
        Assert.Equal(FormatoExtrato.Desconhecido, ExtratoArquivoParser.Detectar(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, "a.csv"));
    }

    [Fact]
    public void Le_o_texto_em_utf8_ou_latin1()
    {
        Assert.Equal("Histórico", ExtratoArquivoParser.LerTexto(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Histórico")).ToArray()));
        Assert.Equal("Histórico", ExtratoArquivoParser.LerTexto(Encoding.Latin1.GetBytes("Histórico")));
    }

    [Fact]
    public void Ofx_sgml_traz_o_pix_com_hora_e_o_nome_inteiro()
    {
        var extrato = ExtratoArquivoParser.InterpretarOfx(OfxSgml);

        Assert.Equal(2, extrato.Lancamentos.Count);
        Assert.Equal("24/11/2026 a 27/11/2026", extrato.Periodo);

        var pix = Assert.Single(extrato.PixRecebidos);
        Assert.Equal(new DateTime(2026, 11, 27, 20, 27, 47), pix.DataHora);
        Assert.Equal("272027", pix.Documento);
        Assert.Equal("CRED PIX CHAVE", pix.Historico);
        Assert.Equal("Ana Exemplo da Silva Costa", pix.Nome);   // sem o corte de 18 letras do PDF
        Assert.Equal(50m, pix.Valor);

        var debito = extrato.Lancamentos.Single(l => !l.Credito);
        Assert.Equal(145m, debito.Valor);
        Assert.Equal(new DateTime(2026, 11, 24), debito.DataHora);
        Assert.Equal("202611240001", debito.Documento);          // sem CHECKNUM, vale o FITID
    }

    [Fact]
    public void Ofx_xml_junta_memo_e_nome()
    {
        var pix = Assert.Single(ExtratoArquivoParser.InterpretarOfx(OfxXml).PixRecebidos);

        Assert.Equal("CRED PIX CHAVE", pix.Historico);
        Assert.Equal("Bruno Teste", pix.Nome);
        Assert.Equal(10m, pix.Valor);
        Assert.Equal("X1", pix.Documento);
    }

    [Fact]
    public void Csv_da_caixa_le_credito_debito_e_ignora_o_saldo_do_dia()
    {
        var extrato = ExtratoArquivoParser.InterpretarCsv(CsvCaixa);

        var pix = Assert.Single(extrato.PixRecebidos);
        Assert.Equal(new DateTime(2026, 11, 27), pix.DataHora);
        Assert.Equal("272027", pix.Documento);
        Assert.Equal("Ana Exemplo da Silva Costa", pix.Nome);
        Assert.Equal(50m, pix.Valor);
        Assert.Contains(extrato.Lancamentos, l => !l.Credito && l.Valor == 145m);
    }

    [Fact]
    public void Csv_com_virgula_decimal_hora_e_sinal_no_valor()
    {
        const string csv = """
            Extrato da conta
            Data;Hora;Descrição;Nome;Valor (R$)
            27/11/2026;11:30:48;Pix recebido;Carla Modelo;"1.234,56"
            27/11/2026;12:00:00;Pix enviado;Loja Exemplo;-20,00
            """;

        var extrato = ExtratoArquivoParser.InterpretarCsv(csv);

        var pix = Assert.Single(extrato.PixRecebidos);
        Assert.Equal(new DateTime(2026, 11, 27, 11, 30, 48), pix.DataHora);
        Assert.Equal(1234.56m, pix.Valor);
        Assert.Equal("Carla Modelo", pix.Nome);
        Assert.Contains("Pix", pix.Historico, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrEmpty(pix.Documento));      // sem coluna de documento: código fixo
        Assert.Equal(pix.Documento, ExtratoArquivoParser.InterpretarCsv(csv).PixRecebidos.Single().Documento);
        Assert.Contains(extrato.Lancamentos, l => !l.Credito && l.Valor == 20m);
    }

    [Fact]
    public void Lancamentos_iguais_sem_documento_tem_codigos_diferentes()
    {
        const string csv = """
            Data;Descrição;Valor
            27/11/2026;PIX RECEBIDO Ana Exemplo;6,00
            27/11/2026;PIX RECEBIDO Ana Exemplo;6,00
            """;

        var pix = ExtratoArquivoParser.InterpretarCsv(csv).PixRecebidos.ToList();

        Assert.Equal(2, pix.Count);
        Assert.NotEqual(pix[0].Documento, pix[1].Documento);
        Assert.All(pix, p => Assert.True(p.Documento.Length <= 20));
    }

    [Fact]
    public void Arquivo_sem_lancamentos_ou_sem_colunas_avisa()
    {
        Assert.Throws<InvalidOperationException>(() => ExtratoArquivoParser.InterpretarOfx("<OFX></OFX>"));
        Assert.Throws<InvalidOperationException>(() => ExtratoArquivoParser.InterpretarCsv("a;b;c\n1;2;3"));
        Assert.Throws<InvalidOperationException>(() => ExtratoArquivoParser.InterpretarCsv("Data;Descrição;Valor\n"));
    }
}
