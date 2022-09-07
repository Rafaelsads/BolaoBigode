using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BolaoBigode.Models.Repository
{
    public class JogosRepository
    {

        public string LocalArquivos
        {
            get
            {
                string path = Path.Combine(Environment.CurrentDirectory, @"JogosAnteriores\");
                return path;
            }
        }
        /// <summary>
        /// Retorna o histório de sorteios na ordem inversa da data do sorteio.
        /// </summary>
        /// <returns></returns>
        public List<string> GetListaItensPorArquivo(string arquivo)
        {
            var ultimoResultados = System.IO.File.ReadAllLines(LocalArquivos + arquivo);
            return ultimoResultados.ToList();
        }

        public List<string> GetListaItensPorArquivo(JogosCaixa jogo)
        {
            var arquivo = string.Empty;
            if (jogo.GetType().Name == typeof(JogoTimeMania).Name)
            {
                arquivo = "TimeMania.txt";
            }
            else if (jogo.GetType().Name == typeof(JogoLotoFacil).Name)
            {
                arquivo = "LotoFacil.txt";
            }
            else if (jogo.GetType().Name == typeof(JogoMegaSena).Name)
            {
                arquivo = "MegaSena.txt";
            }
            else if (jogo.GetType().Name == typeof(JogoDiaDeSorte).Name)
            {
                arquivo = "DiaDeSorte.txt";
            }
            else if (jogo.GetType().Name == typeof(JogoQuina).Name)
            {
                arquivo = "Quina.txt";
            }
            else if (jogo.GetType().Name == typeof(JogoDosAnimais).Name)
            {
                arquivo = "JogoDosAnimais.txt";
            }

            if (!string.IsNullOrEmpty(arquivo))
            {
                var ultimoResultados = System.IO.File.ReadAllLines(LocalArquivos + arquivo);
                return ultimoResultados.ToList();
            }


            if (jogo.GetType().Name == typeof(JogoDuplaSena).Name)
            {
                var historicoSorteios = System.IO.File.ReadAllLines(LocalArquivos + "DuplaSenaSorteio1.txt");
                var historicoSorteios2 = System.IO.File.ReadAllLines(LocalArquivos + "DuplaSenaSorteio2.txt");
                List<string> historicoSorteios3 = new List<string>();
                for (var i = 0; i <= historicoSorteios.Count() - 1; i++)
                {
                    historicoSorteios3.Add(historicoSorteios[i]);
                    historicoSorteios3.Add(historicoSorteios2[i]);
                }
                return historicoSorteios3;
            }

            return new List<string>();
        }


    }

}
