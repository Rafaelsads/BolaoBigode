namespace BolaoVille.Domain.Loterias
{
    /// <summary>
    /// Modalidades suportadas. Os valores numéricos fazem parte das URLs
    /// (<c>?TipoConcurso=1</c>) e por isso não devem ser alterados.
    /// </summary>
    public enum TipoConcurso
    {
        MegaSena = 0,
        TimeMania = 1,
        LotoFacil = 2,
        DuplaSena = 3,
        DiaDeSorte = 4,
        Quina = 5,
        /// <summary>
        /// Modalidade removida do site. O valor fica só para o banco continuar
        /// lendo registros antigos gravados com ele; não está no catálogo.
        /// </summary>
        JogoDosAnimais = 6
    }
}
