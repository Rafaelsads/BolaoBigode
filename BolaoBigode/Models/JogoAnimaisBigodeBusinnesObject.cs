using BolaoBigode.Models.Repository;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BolaoBigode.Models
{
    public class JogoAnimaisBigodeBusinnesObject
    {

        public IJogosCaixa JogosCaixa { get; set; }
        private JogosRepository _jogosRepository { get; set; }

        public string LocalArquivos
        {
            get
            {
                string path = Path.Combine(Environment.CurrentDirectory, @"JogosAnteriores\");
                return path;
            }
        }

        public dynamic TituloPagina
        {
            get
            {
                return "Dos Animais";
            }
        }

        public JogoAnimaisBigodeBusinnesObject(IJogosCaixa jogoCaixa)
        {
            _jogosRepository = new JogosRepository();
            CarregarJogo(jogoCaixa);
        }

        public void CarregarJogo(IJogosCaixa jogoCaixa)
        {
            JogosCaixa = GetNew(jogoCaixa);
            JogosCaixa.NumerosIgnorarJogo = string.IsNullOrEmpty(jogoCaixa.NumerosIgnorarJogoView) ? new List<int>() : jogoCaixa.NumerosIgnorarJogoView.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.NumerosUsarNoJogo = string.IsNullOrEmpty(jogoCaixa.NumerosUsarNoJogoView) ? new List<int>() : jogoCaixa.NumerosUsarNoJogoView.Split(",").Select(s => int.Parse(s)).ToList();
            JogosCaixa.TotalJogosEnviar = jogoCaixa.TotalJogosEnviar ?? 0;
            JogosCaixa.ConsiderarDe = jogoCaixa.ConsiderarDe;
            JogosCaixa.ConsiderarAte = jogoCaixa.ConsiderarAte;
            Start();
        }

        // Transforma o jogo no tipo informado
        private IJogosCaixa GetNew(IJogosCaixa jogoCaixa)
        {
            return new JogoDosAnimais(jogoCaixa);
        }

        private void Start()
        {
            NumerosJogosDosAnimais();
            RetiraJogosComBaixaProbabilidadePorSemelhanca();
        }

        private List<int> CompletarJogo(List<int> numerosJogoAlternado)
        {
            Random randNum = new Random();

            numerosJogoAlternado = numerosJogoAlternado
                .Where(w => !JogosCaixa.NumerosIgnorarJogo.Contains(w))
                .Where(w => JogosCaixa.NumerosUsarNoJogo.Count() == 0 || JogosCaixa.NumerosUsarNoJogo.Contains(w))
                .OrderBy(o => o).ToList();

            numerosJogoAlternado = numerosJogoAlternado.OrderBy(o => o).ToList();

            while (numerosJogoAlternado.Count() < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
            {
                randNum = new Random();
                var numRL = randNum.Next(JogosCaixa.RandNumeroAleadorioDe, JogosCaixa.RandNumeroAleadorioAte);
                if (!numerosJogoAlternado.Contains(numRL)
                    && !JogosCaixa.NumerosIgnorarJogo.Contains(numRL)
                    && JogosCaixa.NumerosUsarNoJogo.Count() == 0 || JogosCaixa.NumerosUsarNoJogo.Contains(numRL)
                    )
                {
                    numerosJogoAlternado.Add(numRL);
                }
            }

            numerosJogoAlternado = numerosJogoAlternado.OrderBy(o => o).ToList();
            return numerosJogoAlternado;
        }

        public void NumerosJogosDosAnimais()
        {
            /*
             TODO: ESSE MODELO NÃO FUNCIONAL.
             Levantar caracteristicas dos jogos
             Par, impar, numeros repetidos, reincidencia de resultado, soma dos números,
             para cada caracterisca de um jogo gerar outro semelhante.
             */
            #region Jogos que são considerados com base para geração dos novos números
            var list = new List<int>();
            var ultimoResultados = new List<string>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa).Distinct().ToList();
            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }

            #endregion

            Random randNum = new Random();
            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();

                while (numerosRand.Count() < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
                {
                    // regras
                    numerosRand.Add(randNum.Next(0, 9));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher; pos++)
                {
                    try
                    {
                        var n = AchaNumeroPremiadoJogoDosAnimais(numeros[pos], numerosRand[pos]);
                        if (n > JogosCaixa.DezenaMaximaPossivel)
                        {
                            n = numerosJogoAlternado.First();
                        }
                        numerosJogoAlternado.Add(n);
                    }
                    catch { }
                }

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);

                var maiores = numerosJogoAlternado.Select(s => s).GroupBy(s => s);

                if (numerosJogoAlternado.Count() == JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher - 1 > nn)
                            jogo += ",";
                    }

                    if (UltimosSorteiosJogoDosAnimais(jogo))
                    {
                        listJogos.Add(jogo);
                    }
                }
            }



            JogosCaixa.JogosDaSorte = listJogos.Distinct().ToList();
        }

        /// <summary>
        /// Regras que avaliam se o jogo em questão contempla as regras estatísticas
        /// Jogos com equilibrio entre par/impar, sequênciais...
        /// </summary>
        private void RetiraJogosComBaixaProbabilidadePorSemelhanca()
        {
            var jogos = JogosCaixa.JogosDaSorte;
            List<string> jogosSimilares = new List<string>();
            foreach (var stringEmAnalise in jogos)
            {
                if (string.IsNullOrEmpty(stringEmAnalise))
                {
                    continue;
                }
                var numerosJogoEmAnalise = stringEmAnalise.Split(',').Select(Int32.Parse).ToList();


                foreach (var checkS in jogos)
                {
                    if (jogosSimilares.Contains(checkS) || stringEmAnalise == checkS)
                    {
                        continue;
                    }

                    var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).ToList();

                    numerosJogoVerificar.AddRange(numerosJogoEmAnalise);
                    // se nos 2 conjustos tenho 6 números, um distinct irá retornar lenth 12 se não houver repetição.
                    // quero evitar 3 repetidos 
                    // O objetivo é que dois ou mais jogos não contenham a repetição de a partir do número mínimo de jogos.
                    var totNumeros = numerosJogoVerificar.Count();
                    var totNumerosUnicos = numerosJogoVerificar.Distinct().Count();
                    var totalNumerosRepetidos = (totNumeros - totNumerosUnicos);

                    // no caso da sena pode ter no máximo 2 numeros iguais em cada jogo
                    if (totalNumerosRepetidos > JogosCaixa.QuantidadeDezenasRepetidasSemPremio)
                    {
                        //jogosSimilares.Add(checkS);
                        jogosSimilares.Add(stringEmAnalise);
                    }

                }
            }

            JogosCaixa.JogosSimilares = jogosSimilares;

            JogosCaixa.JogosDaSorte = jogos.Where(s => !jogosSimilares.Contains(s)).ToList();
        }

        public void CarregarHistoricoPercentualParImpar()
        {
            var ultimoResultados = new List<string>();
            var percentuaisParHistorico = new List<decimal>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }

            List<string> jogosSimilares = new List<string>();

            foreach (var checkS in ultimoResultados)
            {
                var par = 0;
                var impar = 0;
                var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();
                foreach (var n in numerosJogoVerificar)
                {
                    if ((n % 2) == 0)
                    {
                        par++;
                    }
                    else
                    {
                        impar++;
                    }
                }

                var perc = (par * 100) / JogosCaixa.QuantidadeDezenasSorteadasEmConcurso;
                percentuaisParHistorico.Add(perc);
            }
            JogosCaixa.PercentuaisParHistorico = percentuaisParHistorico;
        }

        private void SetTotais(int key, Dictionary<int, int> totais, int somar = 1)
        {
            var item = totais.Where(w => w.Key == key).First();
            var v = item.Value;
            totais.Remove(item.Key);
            totais.Add(item.Key, v + somar);
        }


        public int AchaNumeroPremiadoJogoDosAnimais(int numero, int regra)
        {
            switch (regra)
            {
                case 1:
                    numero = numero - 1;
                    break;
                case 2:
                    numero = numero - 2;
                    break;
                case 3:
                    numero = numero - 3;
                    break;
                case 4:
                    numero = numero - 4;
                    break;
                case 5:
                    numero = numero + 1;
                    break;
                case 6:
                    numero = numero + 2;
                    break;
                case 7:
                    numero = numero + 3;
                    break;
                case 8:
                    numero = numero + 4;
                    break;
            }

            if (numero > JogosCaixa.DezenaMaximaPossivel)
            {
                return numero - 5;
            }

            if (numero < 0)
            {
                return numero * -1;
            }

            return numero;
        }


        public bool UltimosSorteiosJogoDosAnimais(string jogo)
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa).Distinct();

            if (historicoSorteios.Contains(jogo))
            {
                return false;
            }

            return true;
        }
    }
}

