namespace BolaoBigode.Models
{
    public class Jogo
    {
        public Jogo()
        {
        }

        public int TotalDezenasPar { get; set; }
        public int TotalDezenasImpar { get; set; }

        // salva a maior sequencia dentro do jogo, ex: mega sena: 01,02,03,05,23,52 - Este jogo conte sequencia max de "3"
        public int MaiorSequenciaDentroDoJogo { get; set; }

        public int ESimilarAoutroJogo { get; set; }

    }


}
