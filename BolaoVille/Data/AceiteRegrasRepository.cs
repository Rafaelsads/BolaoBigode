using BolaoVille.Domain;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BolaoVille.Data
{
    /// <summary>Aceites das regras feitos pelos participantes no site, antes de enviar o valor.</summary>
    public interface IAceiteRegrasRepository
    {
        /// <summary>Registra o aceite da versão em vigor (<see cref="VersaoRegras.Atual"/>).</summary>
        /// <param name="agoraUtc">Momento do aceite (UTC).</param>
        /// <exception cref="ArgumentException">Nome curto, longo demais ou com caracteres inválidos.</exception>
        AceiteRegras Registrar(string nome, DateTime agoraUtc);

        /// <summary>Todos os aceites, do mais recente para o mais antigo.</summary>
        IReadOnlyList<AceiteRegras> Listar();

        /// <summary>
        /// Último aceite de cada pessoa, pelo nome em <see cref="NomeParticipante.Normalizar"/>
        /// (para mostrar ao lado do participante com o mesmo nome).
        /// </summary>
        IReadOnlyDictionary<string, AceiteRegras> UltimoPorNome();

        /// <summary>Exclui o aceite (pedido do titular dos dados). <c>false</c> se não existe.</summary>
        bool Excluir(long id);
    }

    public class AceiteRegrasRepository : IAceiteRegrasRepository
    {
        /// <summary>Mínimo de letras do nome.</summary>
        public const int TamanhoMinimo = 3;

        private readonly BolaoDbContext _db;
        private readonly IOrigemAlteracao _origem;

        public AceiteRegrasRepository(BolaoDbContext db, IOrigemAlteracao origem = null)
        {
            _db = db;
            _origem = origem;
        }

        public AceiteRegras Registrar(string nome, DateTime agoraUtc)
        {
            var limpo = Textos.EspacosSimples(nome);

            if (limpo.Count(char.IsLetter) < TamanhoMinimo)
            {
                throw new ArgumentException($"Informe o nome completo (pelo menos {TamanhoMinimo} letras).", nameof(nome));
            }

            if (limpo.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format))
            {
                throw new ArgumentException("O nome tem caracteres inválidos.", nameof(nome));
            }

            // O nome normalizado pode crescer (alguns alfabetos se decompõem em mais caracteres).
            var normalizado = NomeParticipante.Normalizar(limpo);

            if (limpo.Length > NomeParticipante.TamanhoMaximo || normalizado.Length > NomeParticipante.TamanhoMaximo)
            {
                throw new ArgumentException($"O nome pode ter até {NomeParticipante.TamanhoMaximo} caracteres.", nameof(nome));
            }

            var entidade = new AceiteRegrasEntidade
            {
                Nome = limpo,
                NomeNormalizado = normalizado,
                Versao = VersaoRegras.Atual,
                AceitoEm = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc),
                DeclarouMaioridade = true
            };

            _db.AceitesRegras.Add(entidade);
            _db.SaveChanges();
            return ParaDominio(entidade);
        }

        public IReadOnlyList<AceiteRegras> Listar() =>
            _db.AceitesRegras.AsNoTracking()
                .OrderByDescending(a => a.AceitoEm)
                .ThenByDescending(a => a.Id)
                .AsEnumerable()
                .Select(ParaDominio)
                .ToList();

        public IReadOnlyDictionary<string, AceiteRegras> UltimoPorNome() =>
            _db.AceitesRegras.AsNoTracking()
                .OrderBy(a => a.AceitoEm)
                .ThenBy(a => a.Id)
                .AsEnumerable()
                .GroupBy(a => a.NomeNormalizado)
                .ToDictionary(g => g.Key, g => ParaDominio(g.Last()));

        public bool Excluir(long id)
        {
            var aceite = _db.AceitesRegras.Find(id);

            if (aceite == null)
            {
                return false;
            }

            // O registro de alterações não guarda o nome: a exclusão costuma ser pedido do titular.
            _db.AceitesRegras.Remove(aceite);
            _db.Registrar(_origem, AcaoAdmin.ExcluirAceite,
                detalhe: $"Aceite nº {aceite.Id}, versão {aceite.Versao}, de {aceite.AceitoEm:dd/MM/yyyy HH:mm} (UTC)");
            _db.SaveChanges();
            return true;
        }

        private static AceiteRegras ParaDominio(AceiteRegrasEntidade a) =>
            new(a.Id, a.Nome, a.Versao, DateTime.SpecifyKind(a.AceitoEm, DateTimeKind.Utc));
    }
}
