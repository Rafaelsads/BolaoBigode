using BolaoVille.Domain;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace BolaoVille.Data
{
    /// <summary>
    /// Cópia dos dados do bolão para o administrador guardar onde quiser: um ZIP
    /// com um CSV por tabela (concursos, participantes, apostas, PIX, jogos, fila,
    /// jogos favoritos, prêmios por faixa, carteira, registro de alterações e comprovantes) e os
    /// PDFs dos comprovantes. É uma cópia para consulta: para restaurar o banco,
    /// vale o backup da hospedagem.
    /// </summary>
    /// <remarks>
    /// Os CSV saem no formato do Excel em português: separados por ponto e
    /// vírgula, valores com vírgula decimal, datas no horário de Brasília e
    /// UTF-8 com BOM. Texto que começa com =, +, - ou @ ganha um apóstrofo na
    /// frente, para a planilha não tratá-lo como fórmula (nomes e históricos
    /// vêm do extrato do banco).
    /// </remarks>
    public class CopiaDosDados
    {
        private static readonly CultureInfo Cultura = Brasil.Cultura;
        private static readonly Encoding Utf8ComBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

        private readonly BolaoDbContext _db;

        public CopiaDosDados(BolaoDbContext db)
        {
            _db = db;
        }

        /// <summary>Nome do arquivo para baixar, ex.: bolaoville-copia-2026-12-19-0830.zip.</summary>
        /// <param name="geradaEm">Data e hora da cópia, no horário de Brasília.</param>
        public static string NomeDoArquivo(string bolao, DateTime geradaEm)
        {
            var nome = Textos.ParaUrl(bolao);
            return $"{(nome.Length > 0 ? nome : "bolao")}-copia-{geradaEm.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.zip";
        }

        /// <summary>Grava o ZIP com a cópia em <paramref name="destino"/>, que fica aberto.</summary>
        /// <param name="bolao">Nome do bolão, para o LEIA-ME.</param>
        /// <param name="geradaEm">Data e hora da cópia, no horário de Brasília.</param>
        public void Gravar(Stream destino, string bolao, DateTime geradaEm)
        {
            ArgumentNullException.ThrowIfNull(destino);

            using var zip = new ZipArchive(destino, ZipArchiveMode.Create, leaveOpen: true);

            LeiaMe(zip, bolao, geradaEm);
            Concursos(zip);
            Participantes(zip);
            Apostas(zip);
            Pix(zip);
            Jogos(zip);
            Fila(zip);
            Favoritos(zip);
            PremiosPorFaixa(zip);
            Carteira(zip);
            Alteracoes(zip);
            AceitesRegras(zip);
            Comprovantes(zip);
        }

        // ------------------------------------------------------------------
        // Tabelas
        // ------------------------------------------------------------------

        private static void LeiaMe(ZipArchive zip, string bolao, DateTime geradaEm)
        {
            var texto = $"""
                Cópia dos dados do {bolao}, gerada em {geradaEm.ToString("dd/MM/yyyy 'às' HH:mm", Cultura)} (horário de Brasília).

                É uma cópia para consulta. Os arquivos .csv abrem no Excel ou no LibreOffice:
                separados por ponto e vírgula, valores com vírgula decimal e datas no horário
                de Brasília. Para restaurar o banco do site, use o backup da hospedagem.

                Arquivos:
                - concursos.csv: um concurso por linha (prêmio, valor do jogo, apostas, percentuais e resultado).
                - participantes.csv: os cadastros dos participantes.
                - apostas.csv: o valor apostado por cada participante em cada concurso (a parte dele no rateio).
                - pix.csv: os PIX importados do extrato do banco (entram na carteira; só os antigos têm concurso).
                - jogos.csv: os jogos lidos dos comprovantes.
                - fila.csv: os jogos enviados para a fila de pagamento na Caixa.
                - jogos-favoritos.csv: os jogos favoritos de cada modalidade.
                - premios-por-faixa.csv: o valor do prêmio de cada faixa, informado depois do sorteio.
                - carteira.csv: as entradas e saídas das carteiras dos participantes.
                - alteracoes.csv: o registro de alterações (o que mudou, quando e o IP de quem alterou).
                - aceites-das-regras.csv: quem aceitou as regras no site, qual versão e quando.
                - comprovantes.csv e a pasta comprovantes: os PDFs da Caixa, uma pasta por concurso.
                """;

            var entrada = zip.CreateEntry("LEIA-ME.txt", CompressionLevel.Optimal);
            using var escritor = new StreamWriter(entrada.Open(), Utf8ComBom) { NewLine = "\r\n" };

            foreach (var linha in texto.Split('\n'))
            {
                escritor.WriteLine(linha.TrimEnd('\r'));
            }
        }

        private void Concursos(ZipArchive zip) =>
            GravarCsv(zip, "concursos.csv",
                new[] { "Concurso", "Título", "Modalidade", "Nº na Caixa", "Data do sorteio", "Situação", "Prêmio", "Valor do jogo",
                    "Apostas efetivadas", "% administrador", "% fundo de reserva", "Resultado", "Usa a carteira", "Criado em", "Alterado em" },
                _db.Concursos.AsNoTracking()
                    .OrderBy(c => c.DataSorteio).ThenBy(c => c.Id)
                    .AsEnumerable()
                    .Select(c => new[]
                    {
                        Texto(c.Slug), Texto(c.Titulo), Texto(Modalidade(c.Loteria)), Inteiro(c.NumeroConcurso), Dia(c.DataSorteio),
                        Texto(c.Situacao.ToString()), Valor(c.Premio), Valor(c.ValorPorJogo), Inteiro(c.ApostasEfetivadas),
                        Percentual(c.PercentualAdministrador), Percentual(c.PercentualReserva), Dezenas(c.Resultado),
                        SimNao(c.LancaNaCarteira), Momento(c.CriadoEm), Momento(c.AtualizadoEm)
                    }));

        private void Participantes(ZipArchive zip) =>
            GravarCsv(zip, "participantes.csv",
                new[] { "Id", "Nome", "Administrador (isento do limite)", "Cadastrado em" },
                _db.Participantes.AsNoTracking()
                    .OrderBy(p => p.NomeNormalizado).ThenBy(p => p.Id)
                    .AsEnumerable()
                    .Select(p => new[] { Inteiro(p.Id), Texto(p.Nome), SimNao(p.Administrador), Momento(p.CriadoEm) }));

        private void Apostas(ZipArchive zip) =>
            GravarCsv(zip, "apostas.csv",
                new[] { "Concurso", "Participante", "Valor apostado" },
                _db.Apostas.AsNoTracking()
                    .OrderBy(a => a.Concurso.DataSorteio).ThenBy(a => a.ConcursoId).ThenBy(a => a.Participante.NomeNormalizado)
                    .Select(a => new { a.Concurso.Slug, a.Participante.Nome, a.ValorApostado })
                    .AsEnumerable()
                    .Select(a => new[] { Texto(a.Slug), Texto(a.Nome), Valor(a.ValorApostado) }));

        private void Pix(ZipArchive zip) =>
            GravarCsv(zip, "pix.csv",
                new[] { "Concurso", "Data e hora", "Documento", "Histórico", "Nome no extrato", "Participante", "Valor", "Importado em" },
                _db.PixRecebidos.AsNoTracking()
                    .OrderBy(p => p.Concurso.DataSorteio).ThenBy(p => p.ConcursoId).ThenBy(p => p.DataHora).ThenBy(p => p.Id)
                    .Select(p => new { p.Concurso.Slug, p.DataHora, p.Documento, p.Historico, p.NomeExtrato, Participante = p.Participante.Nome, p.Valor, p.ImportadoEm })
                    .AsEnumerable()
                    .Select(p => new[]
                    {
                        Texto(p.Slug), Hora(p.DataHora), Texto(p.Documento), Texto(p.Historico), Texto(p.NomeExtrato), Texto(p.Participante),
                        Valor(p.Valor), Momento(p.ImportadoEm)
                    }));

        private void Jogos(ZipArchive zip) =>
            GravarCsv(zip, "jogos.csv",
                new[] { "Concurso", "Ordem", "Dezenas", "Comprovante" },
                _db.Jogos.AsNoTracking()
                    .OrderBy(j => j.Concurso.DataSorteio).ThenBy(j => j.ConcursoId).ThenBy(j => j.Ordem)
                    .Select(j => new { j.Concurso.Slug, j.Ordem, j.Dezenas, j.ComprovanteId })
                    .AsEnumerable()
                    .Select(j => new[]
                    {
                        Texto(j.Slug), Inteiro(j.Ordem), Dezenas(j.Dezenas),
                        Texto(j.ComprovanteId is Guid id ? CaminhoDoPdf(j.Slug, id) : null)
                    }));

        private void Fila(ZipArchive zip) =>
            GravarCsv(zip, "fila.csv",
                new[] { "Concurso", "Posição", "Dezenas", "Pago (veio em comprovante)", "Enviado em" },
                _db.JogosFila.AsNoTracking()
                    .OrderBy(f => f.Concurso.DataSorteio).ThenBy(f => f.ConcursoId).ThenBy(f => f.Ordem)
                    .Select(f => new { f.Concurso.Slug, f.Ordem, f.Dezenas, Pago = f.JogoId != null, f.CriadoEm })
                    .AsEnumerable()
                    .Select(f => new[] { Texto(f.Slug), Inteiro(f.Ordem), Dezenas(f.Dezenas), SimNao(f.Pago), Momento(f.CriadoEm) }));

        private void Favoritos(ZipArchive zip) =>
            GravarCsv(zip, "jogos-favoritos.csv",
                new[] { "Modalidade", "Dezenas", "Cadastrado em" },
                _db.JogosFavoritos.AsNoTracking()
                    .OrderBy(f => f.Loteria).ThenBy(f => f.Id)
                    .AsEnumerable()
                    .Select(f => new[] { Texto(Modalidade(f.Loteria)), Dezenas(f.Dezenas), Momento(f.CriadoEm) }));

        private void PremiosPorFaixa(ZipArchive zip) =>
            GravarCsv(zip, "premios-por-faixa.csv",
                new[] { "Concurso", "Acertos", "Valor por aposta premiada" },
                _db.PremiosFaixa.AsNoTracking()
                    .OrderBy(p => p.Concurso.DataSorteio).ThenBy(p => p.ConcursoId).ThenByDescending(p => p.Acertos)
                    .Select(p => new { p.Concurso.Slug, p.Acertos, p.Valor })
                    .AsEnumerable()
                    .Select(p => new[] { Texto(p.Slug), Inteiro(p.Acertos), Valor(p.Valor) }));

        private void Carteira(ZipArchive zip) =>
            GravarCsv(zip, "carteira.csv",
                new[] { "Id", "Participante", "Data", "Lançamento", "Descrição", "Concurso", "Valor", "Lançado em" },
                _db.LancamentosCarteira.AsNoTracking()
                    .OrderBy(l => l.Participante.NomeNormalizado).ThenBy(l => l.ParticipanteId).ThenBy(l => l.Data).ThenBy(l => l.Id)
                    .Select(l => new
                    {
                        l.Id, Participante = l.Participante.Nome, l.Data, l.Tipo, l.Descricao,
                        Concurso = l.Concurso != null ? l.Concurso.Slug : null, l.Valor, l.CriadoEm
                    })
                    .AsEnumerable()
                    .Select(l => new[]
                    {
                        Inteiro(l.Id), Texto(l.Participante), Hora(l.Data), Texto(TiposLancamento.Nome(l.Tipo)), Texto(l.Descricao),
                        Texto(l.Concurso), Valor(l.Valor), Momento(l.CriadoEm)
                    }));

        private void AceitesRegras(ZipArchive zip) =>
            GravarCsv(zip, "aceites-das-regras.csv",
                new[] { "Id", "Nome", "Versão", "Aceito em", "Declarou 18 anos ou mais" },
                _db.AceitesRegras.AsNoTracking()
                    .OrderBy(a => a.AceitoEm).ThenBy(a => a.Id)
                    .AsEnumerable()
                    .Select(a => new[] { Inteiro(a.Id), Texto(a.Nome), Texto(a.Versao), Momento(a.AceitoEm), SimNao(a.DeclarouMaioridade) }));

        private void Alteracoes(ZipArchive zip) =>
            GravarCsv(zip, "alteracoes.csv",
                new[] { "Quando", "Alteração", "Concurso", "Título do concurso", "Participante", "Valor", "Detalhe", "IP" },
                _db.Alteracoes.AsNoTracking()
                    .OrderBy(a => a.RegistradoEm).ThenBy(a => a.Id)
                    .AsEnumerable()
                    .Select(a => new[]
                    {
                        Momento(a.RegistradoEm), Texto(AcoesAdmin.Nome(a.Acao)), Texto(a.ConcursoSlug), Texto(a.ConcursoTitulo),
                        Texto(a.Participante), a.Valor is decimal valor ? Valor(valor) : string.Empty, Texto(a.Detalhe), Texto(a.Ip)
                    }));

        /// <summary>A lista dos comprovantes e os PDFs, um de cada vez (podem ser grandes).</summary>
        private void Comprovantes(ZipArchive zip)
        {
            var comprovantes = _db.Comprovantes.AsNoTracking()
                .OrderBy(c => c.Concurso.DataSorteio).ThenBy(c => c.ConcursoId).ThenBy(c => c.EnviadoEm)
                .Select(c => new { c.Id, c.Concurso.Slug, c.NomeOriginal, c.Tamanho, c.EnviadoEm, c.NumeroCompra, Jogos = c.Jogos.Count })
                .ToList();

            GravarCsv(zip, "comprovantes.csv",
                new[] { "Concurso", "Arquivo na cópia", "Nome do arquivo enviado", "Tamanho (bytes)", "Enviado em", "Nº da compra", "Jogos lidos" },
                comprovantes.Select(c => new[]
                {
                    Texto(c.Slug), Texto(CaminhoDoPdf(c.Slug, c.Id)), Texto(c.NomeOriginal), Inteiro(c.Tamanho), Momento(c.EnviadoEm),
                    Texto(c.NumeroCompra), Inteiro(c.Jogos)
                }));

            foreach (var comprovante in comprovantes)
            {
                var dados = _db.ComprovantesConteudo.AsNoTracking()
                    .Where(c => c.ComprovanteId == comprovante.Id)
                    .Select(c => c.Dados)
                    .FirstOrDefault();

                if (dados == null)
                {
                    continue;
                }

                // PDF já é comprimido: guardar sem compressão é mais rápido e quase não muda o tamanho.
                var entrada = zip.CreateEntry(CaminhoDoPdf(comprovante.Slug, comprovante.Id), CompressionLevel.NoCompression);
                using var saida = entrada.Open();
                saida.Write(dados);
            }
        }

        // ------------------------------------------------------------------
        // CSV
        // ------------------------------------------------------------------

        private static void GravarCsv(ZipArchive zip, string nome, IReadOnlyList<string> cabecalho, IEnumerable<string[]> linhas)
        {
            var entrada = zip.CreateEntry(nome, CompressionLevel.Optimal);
            using var escritor = new StreamWriter(entrada.Open(), Utf8ComBom) { NewLine = "\r\n" };

            escritor.WriteLine(string.Join(';', cabecalho.Select(Texto)));

            foreach (var linha in linhas)
            {
                escritor.WriteLine(string.Join(';', linha));
            }
        }

        /// <summary>
        /// Célula de texto: entre aspas quando tem ponto e vírgula, aspas ou quebra
        /// de linha, e com apóstrofo na frente quando começaria uma fórmula.
        /// </summary>
        public static string Texto(string valor)
        {
            if (string.IsNullOrEmpty(valor))
            {
                return string.Empty;
            }

            if (valor[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            {
                valor = "'" + valor;
            }

            return valor.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0
                ? "\"" + valor.Replace("\"", "\"\"") + "\""
                : valor;
        }

        private static string Valor(decimal valor) => valor.ToString("0.00", Cultura);

        private static string Percentual(decimal valor) => valor.ToString("0.##", Cultura);

        private static string Inteiro(long valor) => valor.ToString(CultureInfo.InvariantCulture);

        private static string Inteiro(long? valor) => valor?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

        private static string SimNao(bool valor) => valor ? "Sim" : "Não";

        private static string Dia(DateOnly? data) => data?.ToString("dd/MM/yyyy", Cultura) ?? string.Empty;

        /// <summary>Data e hora já no horário de Brasília (PIX do extrato, lançamentos da carteira).</summary>
        private static string Hora(DateTime data) => data.ToString("dd/MM/yyyy HH:mm:ss", Cultura);

        /// <summary>Momento gravado em UTC, mostrado no horário de Brasília.</summary>
        private static string Momento(DateTime utc) => Hora(Brasil.DeUtc(utc));

        private static string Dezenas(int[] dezenas) =>
            dezenas == null || dezenas.Length == 0 ? string.Empty : string.Join(",", dezenas.Select(d => d.ToString(CultureInfo.InvariantCulture)));

        private static string Modalidade(TipoConcurso loteria) => CatalogoLoterias.NomeDe(loteria);

        private static string CaminhoDoPdf(string concurso, Guid comprovante) => $"comprovantes/{concurso}/{comprovante:N}.pdf";
    }
}
