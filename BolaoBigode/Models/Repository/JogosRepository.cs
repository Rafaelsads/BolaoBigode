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
    }

}
