namespace BolaoBigode.ViewModels
{
    /// <summary>Mensagem exibida quando uma tela não tem dados para mostrar.</summary>
    public class EstadoVazioViewModel
    {
        public string Icone { get; set; } = "bi-inbox";

        public string Titulo { get; set; }

        public string Descricao { get; set; }
    }
}
