using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;

namespace BolaoVille.Data
{
    /// <summary>
    /// Banco do bolão (PostgreSQL). Nomes de tabelas e colunas em snake_case
    /// (convenção do PostgreSQL), configurado em <c>UseSnakeCaseNamingConvention</c>.
    /// Também guarda as chaves de proteção de dados (cookie de login e
    /// antiforgery), para que continuem válidas depois de cada publicação.
    /// </summary>
    public class BolaoDbContext : DbContext, IDataProtectionKeyContext
    {
        public BolaoDbContext(DbContextOptions<BolaoDbContext> options) : base(options)
        {
        }

        public DbSet<ConcursoEntidade> Concursos => Set<ConcursoEntidade>();

        public DbSet<ParticipanteEntidade> Participantes => Set<ParticipanteEntidade>();

        public DbSet<ApostaEntidade> Apostas => Set<ApostaEntidade>();

        public DbSet<JogoEntidade> Jogos => Set<JogoEntidade>();

        /// <summary>Jogos gerados e enviados ao concurso, aguardando o pagamento na Caixa.</summary>
        public DbSet<JogoFilaEntidade> JogosFila => Set<JogoFilaEntidade>();

        /// <summary>Jogos favoritos de cada modalidade, para enviar junto com os gerados.</summary>
        public DbSet<JogoFavoritoEntidade> JogosFavoritos => Set<JogoFavoritoEntidade>();

        public DbSet<ComprovanteEntidade> Comprovantes => Set<ComprovanteEntidade>();

        public DbSet<ComprovanteConteudoEntidade> ComprovantesConteudo => Set<ComprovanteConteudoEntidade>();

        public DbSet<SorteioEntidade> Sorteios => Set<SorteioEntidade>();

        public DbSet<PixRecebidoEntidade> PixRecebidos => Set<PixRecebidoEntidade>();

        public DbSet<PremioFaixaEntidade> PremiosFaixa => Set<PremioFaixaEntidade>();

        /// <summary>Movimentos da carteira de cada participante (entradas e saídas).</summary>
        public DbSet<LancamentoCarteiraEntidade> LancamentosCarteira => Set<LancamentoCarteiraEntidade>();

        /// <summary>Rateio oficial (prêmio por faixa) dos concursos da Caixa.</summary>
        public DbSet<RateioEntidade> Rateios => Set<RateioEntidade>();

        /// <summary>Próximo concurso de cada modalidade, segundo a Caixa.</summary>
        public DbSet<ProximoConcursoEntidade> ProximosConcursos => Set<ProximoConcursoEntidade>();

        /// <summary>Registro das alterações feitas pelo administrador (auditoria).</summary>
        public DbSet<AlteracaoEntidade> Alteracoes => Set<AlteracaoEntidade>();

        /// <summary>Aceites das regras registrados pelos participantes no site.</summary>
        public DbSet<AceiteRegrasEntidade> AceitesRegras => Set<AceiteRegrasEntidade>();

        /// <summary>Chaves do ASP.NET Core Data Protection (tabela data_protection_keys).</summary>
        public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }

        protected override void OnModelCreating(ModelBuilder modelo)
        {
            modelo.Entity<ConcursoEntidade>(e =>
            {
                e.HasIndex(c => c.Slug).IsUnique();
                e.Property(c => c.Slug).HasMaxLength(80).IsRequired();
                e.Property(c => c.Titulo).HasMaxLength(80).IsRequired();
                e.Property(c => c.Loteria).HasConversion<string>().HasMaxLength(30);
                e.Property(c => c.Situacao).HasConversion<string>().HasMaxLength(20);
                e.Property(c => c.Premio).HasPrecision(16, 2);
                e.Property(c => c.ValorPorJogo).HasPrecision(10, 2);
                e.Property(c => c.PercentualAdministrador).HasPrecision(5, 2);
                e.Property(c => c.PercentualReserva).HasPrecision(5, 2);
                e.HasIndex(c => new { c.DataSorteio, c.CriadoEm });
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("ck_concursos_percentuais",
                        "percentual_administrador >= 0 AND percentual_reserva >= 0 AND percentual_administrador + percentual_reserva <= 100");
                    t.HasCheckConstraint("ck_concursos_valores",
                        "premio >= 0 AND valor_por_jogo >= 0 AND apostas_efetivadas >= 0");
                });
            });

            modelo.Entity<ParticipanteEntidade>(e =>
            {
                e.Property(p => p.Nome).HasMaxLength(NomeParticipante.TamanhoMaximo).IsRequired();
                e.Property(p => p.NomeNormalizado).HasMaxLength(NomeParticipante.TamanhoMaximo).IsRequired();
                e.HasIndex(p => p.NomeNormalizado).IsUnique();
            });

            modelo.Entity<ApostaEntidade>(e =>
            {
                e.Property(a => a.ValorApostado).HasPrecision(12, 2);
                e.HasIndex(a => new { a.ConcursoId, a.ParticipanteId }).IsUnique();
                e.HasOne(a => a.Concurso).WithMany(c => c.Apostas).HasForeignKey(a => a.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(a => a.Participante).WithMany(p => p.Apostas).HasForeignKey(a => a.ParticipanteId).OnDelete(DeleteBehavior.Restrict);
                e.ToTable(t => t.HasCheckConstraint("ck_apostas_valor_apostado", "valor_apostado > 0"));
            });

            modelo.Entity<PixRecebidoEntidade>(e =>
            {
                // Horário do extrato, sem fuso (como aparece no banco).
                e.Property(p => p.DataHora).HasColumnType("timestamp without time zone");
                e.Property(p => p.Documento).HasMaxLength(PixRecebido.TamanhoDocumento).IsRequired();
                e.Property(p => p.Historico).HasMaxLength(PixRecebido.TamanhoHistorico).IsRequired();
                e.Property(p => p.NomeExtrato).HasMaxLength(PixRecebido.TamanhoNomeExtrato).IsRequired();
                e.Property(p => p.Valor).HasPrecision(12, 2);
                e.HasIndex(p => new { p.DataHora, p.Documento, p.Valor }).IsUnique();
                // Os PIX entram na carteira, sem concurso. Só os importados antes disso,
                // nos concursos anteriores à carteira, continuam ligados ao concurso.
                e.HasOne(p => p.Concurso).WithMany(c => c.Pix).HasForeignKey(p => p.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(p => p.Participante).WithMany().HasForeignKey(p => p.ParticipanteId).OnDelete(DeleteBehavior.Restrict);
                e.ToTable(t => t.HasCheckConstraint("ck_pix_recebidos_valor", "valor > 0"));
            });

            modelo.Entity<LancamentoCarteiraEntidade>(e =>
            {
                e.Property(l => l.Tipo).HasConversion<string>().HasMaxLength(20);
                // Horário de Brasília, sem fuso (como os PIX do extrato).
                e.Property(l => l.Data).HasColumnType("timestamp without time zone");
                e.Property(l => l.Descricao).HasMaxLength(LancamentoCarteira.TamanhoDescricao).IsRequired();
                e.Property(l => l.Valor).HasPrecision(12, 2);
                e.HasIndex(l => new { l.ParticipanteId, l.Data });
                // Cada PIX gera uma única entrada; excluir o PIX exclui a entrada.
                e.HasIndex(l => l.PixId).IsUnique();
                // Depósito avulso, aposta, prêmio e fundo de reserva: um lançamento por participante em cada concurso.
                e.HasIndex(l => new { l.ConcursoId, l.ParticipanteId, l.Tipo })
                    .IsUnique()
                    .HasFilter("tipo IN ('DepositoAvulso', 'ApostaConcurso', 'PremioConcurso', 'ReservaConcurso')");
                e.HasOne(l => l.Participante).WithMany().HasForeignKey(l => l.ParticipanteId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(l => l.Concurso).WithMany().HasForeignKey(l => l.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(l => l.Pix).WithMany().HasForeignKey(l => l.PixId).OnDelete(DeleteBehavior.Cascade);
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("ck_lancamentos_carteira_sinal",
                        "(tipo IN ('PixRecebido', 'DepositoAvulso', 'Credito', 'PremioConcurso', 'ReservaConcurso') AND valor > 0) OR (tipo IN ('ApostaConcurso', 'Debito') AND valor < 0)");
                    t.HasCheckConstraint("ck_lancamentos_carteira_pix",
                        "(tipo = 'PixRecebido') = (pix_id IS NOT NULL)");
                    // PIX, depósito avulso e lançamentos manuais são da carteira; os demais vêm de um concurso.
                    t.HasCheckConstraint("ck_lancamentos_carteira_concurso",
                        "tipo IN ('PixRecebido', 'DepositoAvulso', 'Credito', 'Debito') OR concurso_id IS NOT NULL");
                });
            });

            modelo.Entity<JogoEntidade>(e =>
            {
                e.Property(j => j.Dezenas).IsRequired();
                e.HasIndex(j => new { j.ConcursoId, j.Ordem }).IsUnique();
                e.HasOne(j => j.Concurso).WithMany(c => c.Jogos).HasForeignKey(j => j.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                // Remover o comprovante remove os jogos lidos dele.
                e.HasOne(j => j.Comprovante).WithMany(c => c.Jogos).HasForeignKey(j => j.ComprovanteId).OnDelete(DeleteBehavior.Cascade);
            });

            modelo.Entity<JogoFilaEntidade>(e =>
            {
                e.Property(j => j.Dezenas).IsRequired();
                e.HasIndex(j => new { j.ConcursoId, j.Ordem }).IsUnique();
                // As dezenas são gravadas em ordem crescente: o mesmo jogo não entra duas vezes na fila.
                e.HasIndex(j => new { j.ConcursoId, j.Dezenas }).IsUnique();
                e.HasOne(j => j.Concurso).WithMany(c => c.Fila).HasForeignKey(j => j.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                // Pago = ligado a um jogo lido de comprovante. Remover o comprovante
                // remove o jogo e o da fila volta a "não pago".
                e.HasOne(j => j.Jogo).WithOne().HasForeignKey<JogoFilaEntidade>(j => j.JogoId).OnDelete(DeleteBehavior.SetNull);
                e.ToTable(t => t.HasCheckConstraint("ck_jogos_fila_dezenas", "cardinality(dezenas) > 0"));
            });

            modelo.Entity<JogoFavoritoEntidade>(e =>
            {
                e.Property(f => f.Loteria).HasConversion<string>().HasMaxLength(30);
                e.Property(f => f.Dezenas).IsRequired();
                // As dezenas são gravadas em ordem crescente: o mesmo jogo não entra duas vezes nos favoritos.
                e.HasIndex(f => new { f.Loteria, f.Dezenas }).IsUnique();
                e.ToTable(t => t.HasCheckConstraint("ck_jogos_favoritos_dezenas", "cardinality(dezenas) > 0"));
            });

            modelo.Entity<ComprovanteEntidade>(e =>
            {
                e.Property(c => c.NomeOriginal).HasMaxLength(255).IsRequired();
                e.Property(c => c.NumeroCompra).HasMaxLength(30);
                e.HasOne(c => c.Concurso).WithMany(c => c.Comprovantes).HasForeignKey(c => c.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(c => c.Conteudo).WithOne().HasForeignKey<ComprovanteConteudoEntidade>(c => c.ComprovanteId).OnDelete(DeleteBehavior.Cascade);
            });

            modelo.Entity<PremioFaixaEntidade>(e =>
            {
                e.HasKey(p => new { p.ConcursoId, p.Acertos });
                e.Property(p => p.Valor).HasPrecision(16, 2);
                e.HasOne(p => p.Concurso).WithMany(c => c.PremiosFaixa).HasForeignKey(p => p.ConcursoId).OnDelete(DeleteBehavior.Cascade);
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("ck_premios_faixa_acertos", "acertos > 0");
                    t.HasCheckConstraint("ck_premios_faixa_valor", "valor >= 0");
                });
            });

            modelo.Entity<ComprovanteConteudoEntidade>(e =>
            {
                e.HasKey(c => c.ComprovanteId);
                e.Property(c => c.Dados).IsRequired();
            });

            modelo.Entity<SorteioEntidade>(e =>
            {
                e.Property(s => s.Loteria).HasConversion<string>().HasMaxLength(30);
                e.Property(s => s.Dezenas).IsRequired();
                e.HasIndex(s => new { s.Loteria, s.Sequencia, s.Extracao }).IsUnique();
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("ck_sorteios_sequencia", "sequencia > 0");
                    t.HasCheckConstraint("ck_sorteios_extracao", "extracao IN (1, 2)");
                    t.HasCheckConstraint("ck_sorteios_dezenas", "cardinality(dezenas) > 0");
                });
            });

            modelo.Entity<RateioEntidade>(e =>
            {
                e.HasKey(r => new { r.Loteria, r.NumeroConcurso, r.Faixa });
                e.Property(r => r.Loteria).HasConversion<string>().HasMaxLength(30);
                e.Property(r => r.Descricao).HasMaxLength(60).IsRequired();
                e.Property(r => r.ValorPremio).HasPrecision(16, 2);
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("ck_rateios_faixa", "faixa > 0");
                    t.HasCheckConstraint("ck_rateios_sorteio", "sorteio IN (1, 2)");
                    t.HasCheckConstraint("ck_rateios_ganhadores", "ganhadores >= 0");
                    t.HasCheckConstraint("ck_rateios_valor", "valor_premio >= 0");
                });
            });

            modelo.Entity<ProximoConcursoEntidade>(e =>
            {
                e.HasKey(p => p.Loteria);
                e.Property(p => p.Loteria).HasConversion<string>().HasMaxLength(30);
                e.Property(p => p.ValorEstimado).HasPrecision(16, 2);
                e.ToTable(t => t.HasCheckConstraint("ck_proximos_concursos_numero", "numero > 0"));
            });

            modelo.Entity<AlteracaoEntidade>(e =>
            {
                e.Property(a => a.Acao).HasConversion<string>().HasMaxLength(40);
                e.Property(a => a.ConcursoSlug).HasMaxLength(80);
                e.Property(a => a.ConcursoTitulo).HasMaxLength(80);
                e.Property(a => a.Participante).HasMaxLength(NomeParticipante.TamanhoMaximo);
                e.Property(a => a.Valor).HasPrecision(16, 2);
                e.Property(a => a.Detalhe).HasMaxLength(RegistroDeAlteracoes.TamanhoDetalhe);
                e.Property(a => a.Ip).HasMaxLength(45);
                e.HasIndex(a => a.RegistradoEm);
                e.HasIndex(a => new { a.ConcursoSlug, a.RegistradoEm });
            });

            modelo.Entity<AceiteRegrasEntidade>(e =>
            {
                e.Property(a => a.Nome).HasMaxLength(NomeParticipante.TamanhoMaximo).IsRequired();
                e.Property(a => a.NomeNormalizado).HasMaxLength(NomeParticipante.TamanhoMaximo).IsRequired();
                e.Property(a => a.Versao).HasMaxLength(VersaoRegras.TamanhoMaximo).IsRequired();
                e.HasIndex(a => new { a.NomeNormalizado, a.AceitoEm });
                e.HasIndex(a => a.AceitoEm);
                // Só se aceita declarando ter 18 anos ou mais.
                e.ToTable(t => t.HasCheckConstraint("ck_aceites_regras_maioridade", "declarou_maioridade"));
            });
        }
    }

    public class ConcursoEntidade
    {
        public int Id { get; set; }

        /// <summary>Identificador usado na URL (ex.: "mega-sena-24-2026").</summary>
        public string Slug { get; set; }

        public string Titulo { get; set; }

        public TipoConcurso Loteria { get; set; }

        public int? NumeroConcurso { get; set; }

        public DateOnly? DataSorteio { get; set; }

        public SituacaoConcurso Situacao { get; set; }

        public decimal Premio { get; set; }

        public decimal ValorPorJogo { get; set; }

        public int ApostasEfetivadas { get; set; }

        public decimal PercentualAdministrador { get; set; }

        public decimal PercentualReserva { get; set; }

        /// <summary>Dezenas sorteadas; <c>null</c> até o sorteio.</summary>
        public int[] Resultado { get; set; }

        /// <summary>
        /// A aposta de cada participante sai da carteira dele. A carteira começou
        /// a valer no último concurso cadastrado na época; os anteriores ficam de fora.
        /// </summary>
        public bool LancaNaCarteira { get; set; }

        public DateTime CriadoEm { get; set; }

        public DateTime AtualizadoEm { get; set; }

        public List<ApostaEntidade> Apostas { get; set; } = new();

        public List<JogoEntidade> Jogos { get; set; } = new();

        public List<JogoFilaEntidade> Fila { get; set; } = new();

        public List<ComprovanteEntidade> Comprovantes { get; set; } = new();

        public List<PixRecebidoEntidade> Pix { get; set; } = new();

        public List<PremioFaixaEntidade> PremiosFaixa { get; set; } = new();
    }

    /// <summary>Valor do prêmio de uma faixa de acertos, informado depois do sorteio.</summary>
    public class PremioFaixaEntidade
    {
        public int ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        /// <summary>Quantidade de acertos da faixa (ex.: 2, 3, 4 ou 5 na Quina).</summary>
        public int Acertos { get; set; }

        /// <summary>Valor pago por aposta simples premiada nesta faixa.</summary>
        public decimal Valor { get; set; }
    }

    /// <summary>Pessoa que participa do bolão (reaproveitada entre concursos).</summary>
    public class ParticipanteEntidade
    {
        public int Id { get; set; }

        public string Nome { get; set; }

        /// <summary>Nome em minúsculas e sem acentos, usado para reconhecer a mesma pessoa.</summary>
        public string NomeNormalizado { get; set; }

        public DateTime CriadoEm { get; set; }

        /// <summary>Cadastro do administrador: isento do limite de aporte por concurso (cláusula 3 do contrato).</summary>
        public bool Administrador { get; set; }

        public List<ApostaEntidade> Apostas { get; set; } = new();
    }

    /// <summary>
    /// Quanto um participante aportou em um concurso. Nos concursos da carteira,
    /// o valor é vinculado pelo administrador e sai da carteira como aposta.
    /// </summary>
    public class ApostaEntidade
    {
        public int Id { get; set; }

        public int ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        public int ParticipanteId { get; set; }

        public ParticipanteEntidade Participante { get; set; }

        /// <summary>
        /// Valor apostado pelo participante no concurso: a parte dele no rateio.
        /// Nos concursos da carteira, sai dela como aposta.
        /// </summary>
        public decimal ValorApostado { get; set; }
    }

    /// <summary>PIX recebido, lido do extrato bancário: uma entrada na carteira do participante.</summary>
    public class PixRecebidoEntidade
    {
        public long Id { get; set; }

        /// <summary>Só nos PIX dos concursos anteriores à carteira, importados direto no concurso; <c>null</c> nos demais.</summary>
        public int? ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        public int ParticipanteId { get; set; }

        public ParticipanteEntidade Participante { get; set; }

        public DateTime DataHora { get; set; }

        /// <summary>Nº do documento no extrato.</summary>
        public string Documento { get; set; }

        /// <summary>Ex.: "CRED PIX CHAVE", "PIX RECEBIDO DADOS CONTA".</summary>
        public string Historico { get; set; }

        /// <summary>Nome do favorecido como veio no extrato.</summary>
        public string NomeExtrato { get; set; }

        public decimal Valor { get; set; }

        public DateTime ImportadoEm { get; set; }
    }

    /// <summary>
    /// Movimento da carteira do participante. O PIX entra ao importar o extrato;
    /// a aposta acompanha o valor vinculado em cada concurso (o sistema a mantém);
    /// o prêmio é lançado (e desfeito) por concurso encerrado; crédito e débito
    /// são lançados pelo administrador.
    /// </summary>
    public class LancamentoCarteiraEntidade
    {
        public long Id { get; set; }

        public int ParticipanteId { get; set; }

        public ParticipanteEntidade Participante { get; set; }

        public TipoLancamento Tipo { get; set; }

        /// <summary>Horário de Brasília; no PIX, o do extrato.</summary>
        public DateTime Data { get; set; }

        public string Descricao { get; set; }

        /// <summary>Com sinal: positivo = entrada, negativo = saída.</summary>
        public decimal Valor { get; set; }

        /// <summary>Concurso de origem (aposta, prêmio, fundo de reserva); <c>null</c> nos PIX e lançamentos manuais.</summary>
        public int? ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        /// <summary>PIX que gerou a entrada (só no tipo <see cref="TipoLancamento.PixRecebido"/>).</summary>
        public long? PixId { get; set; }

        public PixRecebidoEntidade Pix { get; set; }

        public DateTime CriadoEm { get; set; }
    }

    public class JogoEntidade
    {
        public long Id { get; set; }

        public int ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        /// <summary>Posição do jogo na lista (1, 2, 3...).</summary>
        public int Ordem { get; set; }

        public int[] Dezenas { get; set; }

        /// <summary>PDF de onde o jogo foi lido; <c>null</c> nos jogos digitados antes da leitura dos PDFs.</summary>
        public Guid? ComprovanteId { get; set; }

        public ComprovanteEntidade Comprovante { get; set; }
    }

    /// <summary>
    /// Jogo gerado na tela de geração e enviado ao concurso, na fila para ser
    /// pago na Caixa. Fica pago quando um comprovante traz as mesmas dezenas.
    /// </summary>
    public class JogoFilaEntidade
    {
        public long Id { get; set; }

        public int ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        /// <summary>Posição na fila (1, 2, 3...).</summary>
        public int Ordem { get; set; }

        /// <summary>Dezenas em ordem crescente.</summary>
        public int[] Dezenas { get; set; }

        /// <summary>Jogo lido do comprovante que pagou este; <c>null</c> enquanto não pago.</summary>
        public long? JogoId { get; set; }

        public JogoEntidade Jogo { get; set; }

        public DateTime CriadoEm { get; set; }
    }

    /// <summary>
    /// Jogo favorito de uma modalidade: fica guardado, sem concurso, para ser
    /// enviado junto com os jogos gerados sempre que o administrador quiser.
    /// </summary>
    public class JogoFavoritoEntidade
    {
        public long Id { get; set; }

        public TipoConcurso Loteria { get; set; }

        /// <summary>Dezenas em ordem crescente.</summary>
        public int[] Dezenas { get; set; }

        public DateTime CriadoEm { get; set; }
    }

    /// <summary>Metadados do PDF; o conteúdo fica em <see cref="ComprovanteConteudoEntidade"/>.</summary>
    public class ComprovanteEntidade
    {
        public Guid Id { get; set; }

        public int ConcursoId { get; set; }

        public ConcursoEntidade Concurso { get; set; }

        public string NomeOriginal { get; set; }

        public long Tamanho { get; set; }

        public DateTime EnviadoEm { get; set; }

        /// <summary>"Número da Compra" lido do comprovante.</summary>
        public string NumeroCompra { get; set; }

        public ComprovanteConteudoEntidade Conteudo { get; set; }

        public List<JogoEntidade> Jogos { get; set; } = new();
    }

    /// <summary>Resultado oficial de um sorteio (histórico usado nas estatísticas).</summary>
    public class SorteioEntidade
    {
        public long Id { get; set; }

        public TipoConcurso Loteria { get; set; }

        /// <summary>Posição cronológica no histórico: 1 = mais antigo.</summary>
        public int Sequencia { get; set; }

        /// <summary>1, ou 2 para o segundo sorteio da Dupla Sena.</summary>
        public short Extracao { get; set; } = 1;

        /// <summary>Dezenas na ordem do sorteio.</summary>
        public int[] Dezenas { get; set; }

        /// <summary>Número oficial do concurso, quando conhecido.</summary>
        public int? NumeroConcurso { get; set; }

        public DateOnly? Data { get; set; }

        public DateTime CriadoEm { get; set; }
    }

    /// <summary>Uma faixa do rateio oficial de um concurso, como a Caixa publica.</summary>
    public class RateioEntidade
    {
        public TipoConcurso Loteria { get; set; }

        public int NumeroConcurso { get; set; }

        /// <summary>Posição da faixa na publicação (1 = principal).</summary>
        public int Faixa { get; set; }

        /// <summary>Texto da Caixa (ex.: "5 acertos", "Time do Coração").</summary>
        public string Descricao { get; set; }

        /// <summary><c>null</c> nas faixas especiais, que não dependem de acertos.</summary>
        public int? Acertos { get; set; }

        /// <summary>1, ou 2 para o segundo sorteio da Dupla Sena.</summary>
        public short Sorteio { get; set; } = 1;

        public int Ganhadores { get; set; }

        /// <summary>Valor pago a cada aposta ganhadora da faixa.</summary>
        public decimal ValorPremio { get; set; }
    }

    /// <summary>Próximo concurso da modalidade (o "jogo em aberto" na Caixa).</summary>
    public class ProximoConcursoEntidade
    {
        public TipoConcurso Loteria { get; set; }

        public int Numero { get; set; }

        public DateOnly? Data { get; set; }

        public decimal ValorEstimado { get; set; }

        /// <summary>O prêmio principal do último concurso acumulou.</summary>
        public bool Acumulado { get; set; }

        /// <summary>Último concurso sorteado quando a informação foi obtida.</summary>
        public int UltimoConcurso { get; set; }

        public DateTime AtualizadoEm { get; set; }
    }

    /// <summary>
    /// Uma alteração feita pelo administrador. Sem chave estrangeira: o registro
    /// continua depois de o concurso ser excluído ou o participante unificado.
    /// </summary>
    public class AlteracaoEntidade
    {
        public long Id { get; set; }

        /// <summary>Momento da alteração (UTC).</summary>
        public DateTime RegistradoEm { get; set; }

        public AcaoAdmin Acao { get; set; }

        /// <summary>Identificador do concurso na URL (o slug, não a chave do banco).</summary>
        public string ConcursoSlug { get; set; }

        public string ConcursoTitulo { get; set; }

        public string Participante { get; set; }

        public decimal? Valor { get; set; }

        public string Detalhe { get; set; }

        public string Ip { get; set; }
    }

    /// <summary>Aceite das regras: quem aceitou, qual versão e quando (veja <see cref="AceiteRegras"/>).</summary>
    public class AceiteRegrasEntidade
    {
        public long Id { get; set; }

        /// <summary>Nome como a pessoa digitou (o mesmo do PIX).</summary>
        public string Nome { get; set; }

        /// <summary>Nome em <see cref="NomeParticipante.Normalizar"/>, para achar o participante.</summary>
        public string NomeNormalizado { get; set; }

        /// <summary>Versão das regras aceita (<see cref="VersaoRegras.Atual"/> no momento do aceite).</summary>
        public string Versao { get; set; }

        /// <summary>Momento do aceite (UTC).</summary>
        public DateTime AceitoEm { get; set; }

        /// <summary>A pessoa declarou ter 18 anos ou mais (obrigatório para aceitar).</summary>
        public bool DeclarouMaioridade { get; set; }
    }

    /// <summary>Bytes do PDF, em tabela própria para não pesar nas consultas.</summary>
    public class ComprovanteConteudoEntidade
    {
        public Guid ComprovanteId { get; set; }

        public byte[] Dados { get; set; }
    }
}
