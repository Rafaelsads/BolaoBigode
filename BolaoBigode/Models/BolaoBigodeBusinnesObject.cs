using BolaoBigode.Models.Repository;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BolaoBigode.Models
{
    public class BolaoBigodeBusinnesObject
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
                if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.TimeMania)
                {
                    return "Time Mania";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.MegaSena)
                {
                    return "Mega Sena";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DuplaSena)
                {
                    return "Dupla Sena";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.LotoFacil)
                {
                    return "Loto Fácil";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte)
                {
                    return "Dia de Sorte";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.Quina)
                {
                    return "Quina";
                }
                else if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.JogoDosAnimais)
                {
                    return "Dos Animais";
                }
                return "Não definido";
            }
        }

        public BolaoBigodeBusinnesObject(IJogosCaixa jogoCaixa)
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
            if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.TimeMania)
            {
                return new JogoTimeMania(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.MegaSena)
            {
                return new JogoMegaSena(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.DuplaSena)
            {
                return new JogoDuplaSena(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.LotoFacil)
            {
                return new JogoLotoFacil(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte)
            {
                return new JogoDiaDeSorte(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.Quina)
            {
                return new JogoQuina(jogoCaixa);
            }
            else if (jogoCaixa.TipoConcurso == Enuns.TipoConcurso.JogoDosAnimais)
            {
                return new JogoDosAnimais(jogoCaixa);
            }
            return jogoCaixa;
        }

        private void Start()
        {
            if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.JogoDosAnimais)
            {
                NumerosRepetidosAnimais();
                CarregarHistoricoSequenciaMaximaMinima();
                CarregarSequenciaMaximaEMiniama();
                CarregarHistoricoPercentualParImpar();
                CarregarIncidenciaRepeticaoColunaDezena();
                NumerosJogosDosAnimais();
                RetiraJogosComBaixaProbabilidadePorSemelhanca();
            }
            else
            {
                CarregarHistoricoSequenciaMaximaMinima();
                CarregarSequenciaMaximaEMiniama();
                CarregarHistoricoPercentualParImpar();
                CarregarIncidenciaRepeticaoColunaDezena();
                NumerosBolaoGenerico();
                RetiraJogosComBaixaProbabilidadePorSemelhanca();
            }
        }

        private List<int> CompletarJogo(List<int> numerosJogoAlternado)
        {
            Random randNum = new Random();

            numerosJogoAlternado = numerosJogoAlternado
                .Where(w => !JogosCaixa.NumerosIgnorarJogo.Contains(w))
                .Where(w => JogosCaixa.NumerosUsarNoJogo.Count() == 0 || JogosCaixa.NumerosUsarNoJogo.Contains(w))
                .Distinct().OrderBy(o => o).ToList();

            numerosJogoAlternado = numerosJogoAlternado.Distinct().OrderBy(o => o).ToList();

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

            numerosJogoAlternado = numerosJogoAlternado.Distinct().OrderBy(o => o).ToList();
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


        public void NumerosRepetidosAnimais()
        {
            var ultimoResultados = new List<string>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa).Distinct().ToList();
            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }
            var repetidos = 0;
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();

                if(numeros.Distinct().Count() < 4)
                {
                    repetidos++;
                }
            }
        }

        public void NumerosBolaoGenerico()
        {
            #region Jogos que são considerados com base para geração dos novos números
            var list = new List<int>();
            var ultimoResultados = new List<string>();
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
                try
                {
                    ultimoResultados.Add(historicoSorteios[j]);
                }
                catch { }

            #endregion

            var listJogos = new List<string>();
            foreach (var s in ultimoResultados)
            {
                var numeros = s.Split(',').Select(Int32.Parse).ToList();
                var numerosRand = new List<int>();
                var numerosJogoAlternado = new List<int>();
                Random randNum = new Random();

                while (numerosRand.Count() < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
                {
                    // regras
                    numerosRand.Add(randNum.Next(1, 20));
                    numerosRand = numerosRand.Distinct().ToList();
                }

                for (var pos = 0; pos < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher; pos++)
                {
                    try
                    {
                        // no caso da timemania tem apenas 7 números sorteados mas 10 números são escolhidos
                        if (pos >= numeros.Count())
                        {
                            break;
                        }
                        numerosJogoAlternado.Add(AchaNumeroPremiado(numeros[pos], numerosRand[pos]));
                    }
                    catch { }
                }

                numerosJogoAlternado = CompletarJogo(numerosJogoAlternado);

                if (numerosJogoAlternado.Count() == JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
                {
                    var jogo = string.Empty;
                    for (var nn = 0; nn < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher; nn++)
                    {
                        jogo += numerosJogoAlternado[nn].ToString();
                        if (JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher - 1 > nn)
                            jogo += ",";
                    }

                    if (UltimosSorteios(jogo))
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
            List<string> jogosSimilares = JogosSimilaresOuJaCadastrados();
            foreach (var stringEmAnalise in jogos)
            {
                if (string.IsNullOrEmpty(stringEmAnalise))
                {
                    continue;
                }
                var numerosJogoEmAnalise = stringEmAnalise.Split(',').Select(Int32.Parse).ToList();

                if (!JogoEstaEntraASequenciaMaximaEMinima(numerosJogoEmAnalise))
                {
                    jogosSimilares.Add(stringEmAnalise);
                    continue;
                }

                // maioria de número pares 'ou exclusivo' maioria de impar
                if (ParImparInvalido(numerosJogoEmAnalise))
                {
                    jogosSimilares.Add(stringEmAnalise);
                    continue;
                }
                // FIM RETIRAR PAR IMPAR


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

        /// <summary>
        /// Informar aqui jogos já cadastros se não
        /// retorne uma lista vazia
        /// </summary>
        /// <returns></returns>
        private List<string> JogosSimilaresOuJaCadastrados()
        {
            // var jogos = "1,2,3,7,9,10,11,13,16,19,20,21,23,24,25|2,3,5,6,7,12,13,15,17,18,20,21,22,23,24|3,4,5,6,7,10,11,15,16,17,18,21,22,24,25|1,2,5,7,8,9,10,11,15,19,20,21,22,23,24|1,4,7,8,9,10,11,14,17,18,20,22,23,24,25|2,3,4,8,10,13,15,17,18,19,20,21,22,23,24|1,2,7,8,9,10,11,13,14,16,17,20,22,23,24|1,3,4,5,8,9,10,11,13,14,16,19,20,23,24|1,6,8,9,10,12,14,15,17,18,19,22,23,24,25|3,4,6,7,8,9,11,12,13,18,21,22,23,24,25|1,3,4,5,6,11,12,13,16,17,20,21,23,24,25|1,5,6,7,8,9,11,12,13,14,19,21,22,23,24|2,3,4,6,8,9,10,12,13,15,16,18,20,23,25|1,2,5,7,8,9,11,12,13,14,18,21,22,24,25|1,4,6,8,10,12,13,14,15,18,19,21,23,24,25|2,3,4,5,6,7,9,11,14,16,18,19,20,21,23|1,3,4,5,7,10,13,15,16,17,19,20,22,23,25|1,4,5,6,7,10,11,14,17,19,20,21,22,24,25|1,2,3,6,9,10,11,14,15,19,20,21,23,24,25|1,5,7,9,10,11,13,14,15,18,20,21,22,24,25|1,2,4,9,10,11,12,13,15,16,19,20,22,23,24|1,8,9,10,11,12,15,16,17,18,19,21,22,23,25|1,3,5,6,7,8,9,12,14,16,18,22,23,24,25|1,3,5,8,9,10,11,12,14,17,18,19,21,23,24|2,5,7,8,10,12,13,14,15,16,21,22,23,24,25|1,2,3,4,6,8,10,11,13,15,17,18,22,23,24|1,3,5,9,10,11,12,13,14,17,18,19,20,23,25|1,2,8,9,10,11,14,15,16,17,21,22,23,24,25|1,3,4,5,6,9,11,13,14,15,18,20,21,23,25|1,4,6,8,9,10,11,12,15,16,17,20,21,24,25|1,4,5,7,8,9,13,14,16,17,18,20,21,23,25|1,2,5,8,10,12,13,14,16,17,18,20,21,22,25|2,5,7,8,9,11,12,13,18,19,20,21,22,23,24|1,3,4,6,9,11,13,14,16,17,18,19,20,22,24|1,4,5,8,9,10,13,14,16,17,19,21,22,24,25|2,4,5,7,8,9,14,15,18,19,21,22,23,24,25|1,2,3,4,7,8,11,12,15,17,18,20,22,23,25|2,5,6,7,8,9,10,13,15,16,17,19,21,22,25|2,5,6,7,8,10,11,12,13,17,18,19,21,22,23|1,2,3,7,8,10,11,12,13,16,18,19,22,23,25|1,5,6,7,8,10,13,15,16,17,18,19,20,22,24|1,2,4,6,7,13,14,15,16,18,19,21,22,23,25|2,3,4,5,7,8,10,13,15,16,17,18,20,21,25|1,2,3,4,6,7,8,10,11,12,13,15,19,24,25|2,4,5,6,7,8,11,12,13,17,19,20,22,23,24|1,2,3,4,5,8,9,12,13,16,17,19,20,21,25|1,2,3,4,8,9,10,11,12,14,15,16,22,24,25|1,3,4,5,9,10,11,14,15,16,17,18,19,21,24|1,3,5,6,7,8,11,13,15,16,19,20,22,24,25|3,5,9,10,11,12,15,17,18,19,20,21,23,24,25|1,2,4,5,7,10,11,12,14,15,17,20,21,24,25|1,3,4,5,6,9,10,13,15,16,19,20,22,23,24|1,3,4,5,7,8,10,12,13,14,15,17,19,21,25|1,2,3,5,6,9,10,12,13,16,18,21,22,23,25|2,3,5,7,10,11,12,13,16,18,19,20,23,24,25|1,2,6,7,8,9,10,12,13,14,15,19,20,21,25|1,3,5,6,7,11,12,13,14,16,17,19,20,24,25|1,3,4,5,6,7,8,13,14,15,18,19,22,23,25|1,2,3,6,7,8,10,11,14,15,16,19,21,22,25|1,2,4,5,6,7,8,9,11,13,17,22,23,24,25|1,3,6,7,8,9,12,15,16,19,21,22,23,24,25|2,3,4,5,8,9,11,13,14,16,17,20,22,23,24|1,2,3,5,6,7,9,11,13,16,18,19,21,22,23|1,4,5,6,10,11,12,14,15,16,19,22,23,24,25|3,4,5,7,8,9,11,12,13,15,16,18,21,22,25|2,3,4,9,11,13,15,16,17,18,19,21,22,23,25|1,3,4,5,7,8,11,12,13,14,18,20,21,22,24|1,2,3,4,6,9,11,12,14,16,17,18,20,21,25|3,5,6,7,8,10,13,14,15,16,18,20,23,24,25|2,3,4,5,7,8,11,12,14,16,19,20,21,23,24|1,2,3,5,8,11,12,13,15,17,18,19,21,22,23|1,3,5,8,10,11,12,13,15,16,17,18,20,21,22|1,2,3,5,7,9,10,12,13,14,16,22,23,24,25|1,2,4,6,9,10,11,13,15,16,17,19,21,24,25|2,5,6,7,8,11,12,13,14,15,19,22,23,24,25|1,2,3,4,6,7,9,10,11,15,16,18,20,23,25|1,2,3,8,9,10,11,12,13,16,17,18,21,22,25|3,4,6,8,10,12,14,15,16,17,18,19,21,23,25|1,4,5,6,10,11,12,13,14,16,18,19,20,22,23|2,3,5,6,7,8,11,12,14,16,17,19,22,23,25|1,2,4,5,7,10,11,12,15,17,18,20,21,22,23|1,2,4,5,6,10,11,13,15,16,17,19,22,23,24|1,2,6,7,8,9,11,12,13,14,15,18,19,23,25|1,6,7,8,9,10,11,13,16,17,19,20,21,22,23|1,2,3,4,5,8,9,10,13,16,17,18,21,23,24|3,4,5,7,8,10,11,13,14,15,17,21,22,24,25|3,4,5,9,10,13,14,15,16,17,18,21,22,23,24|1,2,4,7,11,12,13,15,16,17,18,20,21,22,24|2,3,4,5,6,7,9,14,15,16,18,19,20,22,25|1,2,6,7,8,10,11,13,15,16,17,20,21,23,24|2,4,8,9,10,11,12,13,16,18,19,20,22,24,25|1,3,4,5,6,7,11,14,15,16,17,18,19,21,22|2,5,7,8,10,12,13,16,17,18,19,20,22,24,25|2,4,5,8,9,10,11,14,16,17,18,19,21,24,25|2,3,5,7,8,10,12,13,14,16,17,19,20,23,25|1,2,4,5,8,9,10,12,13,15,18,19,23,24,25|1,4,6,7,8,9,12,14,15,16,18,19,21,23,24|4,6,8,9,10,13,14,15,16,17,19,21,22,23,24|2,6,7,8,9,12,14,15,16,17,19,21,22,24,25|1,3,4,6,7,9,12,13,14,16,18,19,22,23,24|1,2,4,5,6,9,10,11,12,14,15,19,20,24,25|1,3,6,8,11,12,13,15,16,18,19,20,22,23,24|2,4,6,7,8,9,11,12,16,18,19,20,21,23,24|1,2,3,4,10,11,12,13,15,17,18,19,21,22,25|1,2,3,5,6,10,11,15,16,17,18,20,21,22,24|2,3,4,5,6,7,9,10,11,19,20,21,22,23,24|1,2,3,4,6,9,10,11,12,13,14,18,20,21,24|3,5,6,7,8,9,10,12,13,15,17,18,22,24,25|4,5,7,8,10,11,12,14,15,16,18,19,21,22,24|1,2,3,4,6,7,8,9,13,14,18,20,21,24,25|1,3,5,7,9,11,12,14,15,16,18,19,20,23,25|1,3,5,6,9,10,12,13,15,17,19,20,21,22,25|1,2,3,6,7,10,11,13,14,16,18,19,20,21,24|1,3,4,7,9,10,11,12,13,16,18,20,21,24,25|1,3,4,6,7,8,9,10,12,17,20,21,22,23,25|5,6,7,8,9,11,12,13,14,15,17,19,20,22,25|1,2,5,6,7,12,13,15,16,17,19,21,23,24,25|1,2,3,5,7,8,9,10,14,17,18,19,20,21,22|1,2,4,5,7,10,11,13,14,15,17,19,23,24,25|1,2,5,6,7,8,14,17,18,19,20,21,22,23,24|1,3,6,7,9,10,11,13,15,17,18,19,21,22,24|2,4,5,6,7,8,9,12,13,14,15,17,21,23,24|1,2,5,6,7,9,10,11,15,16,17,19,20,21,24|2,3,4,5,7,8,11,13,15,16,19,20,21,22,24|1,2,5,7,8,10,13,16,17,18,19,20,21,23,24|1,3,5,6,9,11,12,14,15,16,17,20,21,22,24|2,5,6,7,10,11,12,13,15,16,17,18,20,21,24|2,3,5,6,7,8,10,13,14,15,17,19,23,24,25|1,2,3,4,9,10,12,13,14,15,19,20,21,22,24|2,6,7,8,9,10,12,14,15,16,17,18,20,21,25|1,5,6,7,8,9,10,12,13,14,15,18,20,23,25|1,4,7,8,9,11,12,14,15,16,17,19,23,24,25|2,5,6,7,9,12,13,14,15,16,17,18,19,20,21|3,6,7,8,10,11,12,13,16,19,20,21,22,24,25|4,7,9,10,13,14,15,17,18,19,20,21,22,23,24|1,3,4,7,8,10,14,15,17,18,19,21,22,23,24|1,2,3,4,7,10,13,14,15,18,19,20,21,23,24|1,2,3,6,7,8,9,12,13,14,15,16,18,20,22|2,3,4,7,8,10,11,12,15,16,17,18,19,21,24|1,2,5,6,8,10,11,12,14,16,18,22,23,24,25|1,2,3,4,9,10,11,13,14,15,16,21,22,23,24|1,5,6,8,10,15,16,17,18,19,21,22,23,24,25|1,3,5,6,7,8,9,12,14,15,20,21,22,23,24|2,5,6,7,8,11,13,14,15,17,18,19,20,22,23|1,5,6,7,8,10,11,13,14,17,18,19,21,23,24|1,2,3,4,6,8,10,12,14,19,20,22,23,24,25|1,4,6,7,8,9,10,11,14,16,17,20,21,23,24|1,2,3,4,8,10,11,12,14,15,16,19,21,23,24|1,2,3,4,6,7,8,9,10,14,18,19,20,23,24|2,3,5,6,8,9,10,11,13,15,16,18,19,22,23|2,3,4,9,10,11,12,14,15,16,17,19,20,22,24|1,2,4,7,9,11,12,14,15,16,19,20,21,22,23|1,2,3,4,5,7,9,13,14,15,17,18,19,24,25|2,4,5,6,7,11,13,14,15,17,18,19,21,23,24|1,3,6,9,10,13,14,15,16,17,19,21,22,24,25|1,2,4,8,9,11,12,13,14,16,17,19,20,23,24|1,3,6,7,8,9,12,14,16,17,19,20,21,23,24|2,3,4,7,10,11,12,13,16,17,18,19,20,21,25|1,4,5,6,9,10,11,13,15,16,17,18,20,21,24|1,2,4,6,7,9,10,12,13,15,16,17,20,21,23|2,3,4,5,7,8,9,12,13,14,16,17,18,20,25|1,2,4,5,6,7,10,12,16,17,19,21,22,23,25|1,5,6,7,9,11,13,15,16,17,18,19,20,22,25|1,2,3,4,7,8,9,12,13,15,16,17,18,22,23|1,4,5,6,8,9,10,11,14,15,17,21,23,24,25|1,2,4,7,8,9,10,12,14,15,16,17,18,19,25|2,3,4,7,9,12,13,14,15,17,19,20,21,22,23|1,3,4,6,8,9,10,11,12,15,16,18,22,23,25|1,2,3,8,9,10,11,12,13,15,18,19,20,21,24|1,2,3,4,7,8,10,12,15,16,17,19,20,22,23|1,2,3,5,6,8,9,12,14,15,16,17,20,24,25|2,4,8,9,11,13,14,15,16,19,20,21,22,23,24|3,4,5,6,8,9,10,11,14,18,19,20,22,23,24|3,4,5,6,10,13,14,15,16,18,19,20,21,23,24|2,3,8,9,11,12,14,15,16,17,18,19,21,22,23|1,2,4,5,6,7,8,9,13,16,18,19,23,24,25|1,4,8,9,10,11,13,14,16,17,18,19,20,21,25|1,2,3,5,7,9,11,12,13,15,16,17,18,20,22|2,3,4,7,9,10,12,13,14,15,18,19,22,23,24|1,2,3,4,6,7,10,11,12,13,14,15,19,20,21|2,3,5,9,11,12,13,14,17,18,20,21,22,23,25|3,4,5,9,11,12,13,14,15,17,18,19,21,22,24|1,2,4,5,7,9,10,12,15,18,19,20,22,23,24|2,3,4,7,8,10,12,13,14,15,17,18,19,20,23|1,3,4,7,9,10,11,13,14,15,16,17,20,22,25|5,7,8,9,11,12,13,16,17,19,20,21,22,23,25|2,3,5,6,7,8,10,11,12,13,14,19,20,23,24|2,3,6,7,8,9,12,13,14,15,20,22,23,24,25|1,3,4,6,10,11,13,14,15,16,19,20,21,22,23|2,3,4,5,7,8,9,10,12,13,14,17,19,21,24|1,3,4,6,8,11,13,14,15,18,20,21,22,23,24|1,2,3,4,7,8,11,12,14,16,17,18,19,20,22|1,3,4,5,7,9,10,12,16,17,18,19,21,22,24|4,6,7,8,12,14,15,16,17,19,20,21,22,23,24|2,5,6,8,11,12,13,14,16,18,20,21,22,23,25|1,2,3,4,8,9,13,14,15,17,18,19,20,21,25|2,3,4,5,7,9,11,14,15,16,17,19,20,21,22|2,3,6,7,9,10,12,13,14,15,16,18,19,21,25|2,3,4,6,8,9,10,12,13,14,16,17,19,23,24|1,5,6,7,8,10,11,12,13,14,16,17,18,21,22|1,5,6,7,8,10,11,12,14,15,16,19,21,23,24|1,2,4,6,7,8,9,11,12,15,17,19,21,22,25|2,4,5,7,8,10,11,12,14,15,18,19,20,22,23|1,2,3,4,5,7,8,9,14,15,16,18,19,23,25|2,3,4,5,7,9,12,13,14,15,16,17,21,22,24|1,4,5,6,7,8,10,11,12,15,17,18,20,23,25|1,2,4,5,6,9,13,14,16,18,19,20,21,22,25|1,4,5,6,7,8,11,14,15,16,17,18,22,23,24|1,2,3,4,6,7,8,10,11,12,14,15,18,21,25|2,4,6,7,9,10,12,13,14,15,16,17,22,24,25|1,3,4,5,6,8,9,11,13,14,17,19,20,22,23|1,2,3,4,5,6,8,12,14,16,18,19,20,21,23|3,6,7,9,10,12,13,14,15,16,17,19,22,23,25|1,3,4,6,7,8,9,11,12,17,18,19,20,22,23|3,4,6,7,9,11,12,15,16,17,18,19,22,23,24|1,3,4,5,6,8,12,13,14,15,16,17,21,22,24|1,3,5,6,7,8,9,11,14,15,18,20,22,24,25|1,2,6,7,8,9,11,15,17,18,19,20,21,22,23|1,3,4,5,8,9,11,13,15,16,17,20,21,22,24|1,2,3,4,5,8,10,11,14,15,16,20,21,22,23|2,4,7,8,9,11,12,13,14,15,16,18,19,21,24|1,2,3,4,5,7,8,11,12,13,15,19,20,21,25|1,3,4,7,8,10,11,14,16,18,19,20,22,23,25|1,2,4,5,6,7,12,13,15,17,18,19,20,22,24|1,3,4,5,8,9,10,12,15,16,17,18,20,21,23|1,2,6,10,11,13,14,15,16,17,18,20,21,24,25|1,3,4,5,7,11,14,16,17,19,20,21,23,24,25|1,2,4,5,7,8,10,11,12,14,18,21,22,23,24|1,2,4,5,6,8,9,10,11,12,13,15,19,22,23|3,5,6,7,8,9,12,16,17,18,19,20,21,23,25|1,2,3,4,5,8,9,13,14,15,16,18,20,21,23|4,5,6,7,8,9,11,12,13,14,16,19,20,22,23|1,2,3,8,13,14,17,18,19,20,21,22,23,24,25|2,4,5,6,7,9,10,11,12,13,15,17,18,19,22|1,3,4,5,8,9,10,12,13,14,16,17,18,19,24|2,3,4,6,7,10,11,12,13,15,16,18,19,22,24|1,2,4,5,6,8,10,13,14,15,16,17,18,20,21|1,2,4,5,6,7,9,10,11,14,16,19,20,21,22|1,4,5,7,8,11,12,13,14,15,17,18,21,22,25|2,3,6,7,10,12,13,15,16,17,18,19,20,22,23|1,2,3,5,6,8,9,11,13,14,15,16,17,19,24|2,3,4,6,7,8,11,12,13,14,16,19,22,23,24|1,4,7,8,9,11,12,13,15,16,18,20,22,24,25|1,5,6,7,9,13,15,17,18,19,20,21,22,23,24|1,3,4,6,7,8,9,11,12,13,14,15,18,20,25|3,5,6,7,9,10,12,13,16,17,18,21,23,24,25|1,2,3,6,8,9,11,14,17,19,20,21,22,23,24|1,2,4,5,7,8,11,13,15,16,17,20,21,22,25|1,3,4,6,7,8,11,13,14,15,17,18,19,20,22|3,5,6,7,8,9,11,13,15,16,18,20,21,22,24|1,2,4,5,6,7,8,12,14,15,16,17,19,22,24|2,3,5,6,8,9,11,12,13,15,17,19,21,23,24|1,2,3,5,7,9,12,13,14,15,16,17,19,22,23|2,3,5,7,8,9,10,11,13,14,16,19,20,22,23|2,3,6,7,8,9,11,12,13,14,16,17,20,21,23|3,4,5,7,9,10,11,16,17,18,19,20,22,23,25|1,2,4,7,8,9,13,14,15,17,18,19,20,23,24|1,3,4,5,7,9,10,11,12,14,17,18,19,22,23|1,4,5,6,7,8,10,12,14,15,16,19,20,24,25|2,3,4,7,8,9,11,13,14,15,16,18,19,20,23|1,4,7,9,10,12,13,15,16,18,19,20,23,24,25|1,2,4,5,6,9,11,12,13,14,15,17,18,19,25|1,3,4,5,6,7,10,11,13,14,15,19,22,23,24|3,7,9,10,11,12,14,15,16,18,19,21,22,24,25|4,5,6,8,9,10,12,13,14,16,18,21,22,23,25|3,4,5,8,10,12,14,16,17,18,19,21,22,23,24|1,3,4,7,9,10,11,13,14,18,20,21,22,23,25|1,5,6,8,9,10,11,13,15,16,17,18,23,24,25|1,2,5,6,7,9,10,11,12,13,16,17,23,24,25|3,4,5,6,9,10,11,12,14,16,17,19,21,22,24|1,4,5,7,10,11,12,13,15,16,18,19,21,23,24|1,3,4,5,6,8,10,11,12,14,15,16,18,21,23|1,2,3,4,5,6,8,10,11,14,15,22,23,24,25|1,2,3,4,6,7,9,10,11,13,16,17,18,19,21|1,2,3,4,7,8,10,12,13,14,15,17,20,22,24|1,2,5,6,7,8,9,11,13,14,15,16,18,21,24|2,3,4,5,8,9,10,12,13,15,17,18,19,22,23|1,2,3,6,7,9,11,12,14,15,17,18,21,22,23|5,6,8,9,10,11,13,14,15,16,17,18,20,21,22|1,3,4,10,12,14,15,16,17,18,20,21,22,23,24|2,3,4,5,6,10,11,12,14,16,18,19,20,21,22|1,2,4,5,6,7,10,11,13,14,16,19,21,24,25|2,4,6,7,8,9,10,11,13,14,18,19,21,22,24|2,4,5,6,7,8,10,12,13,15,16,18,20,23,24|2,4,6,7,9,11,12,13,14,15,17,18,20,21,24|1,2,3,5,6,7,9,12,14,15,16,18,20,21,24|2,3,4,6,7,8,10,11,14,15,16,19,20,21,24|1,2,6,7,9,10,12,13,14,15,18,19,21,23,24|2,3,4,5,6,8,9,10,14,15,17,19,21,22,25|1,3,4,5,6,7,8,11,13,17,18,19,20,23,25|1,3,5,6,8,11,12,13,14,15,16,18,19,20,21|2,3,4,5,7,8,10,15,16,18,19,20,22,24,25|1,6,7,8,9,10,13,15,16,17,18,20,21,24,25|1,3,4,5,7,9,13,14,15,16,18,19,20,21,22|1,2,5,6,7,10,12,14,16,17,18,19,20,24,25|1,5,6,7,8,11,13,14,15,16,17,19,20,23,24|3,4,5,6,8,9,10,11,12,13,17,18,19,21,25|2,3,4,7,8,9,10,11,12,16,18,19,21,22,25|1,2,4,6,7,8,14,16,17,18,20,21,23,24,25|1,3,5,6,7,8,13,14,15,16,17,18,20,21,23|1,2,3,5,6,8,10,11,13,14,15,17,21,23,24|1,2,5,7,10,11,13,15,16,17,18,19,22,23,25|2,6,8,9,10,11,12,13,15,16,17,20,21,22,25|2,3,6,7,8,9,10,11,15,17,18,20,21,24,25|1,4,5,7,8,9,10,11,15,16,18,19,20,21,24|1,2,3,4,7,8,9,10,11,15,16,17,21,23,24|2,4,6,7,9,11,13,14,15,17,18,19,20,22,25|2,4,6,7,8,9,10,12,14,16,17,19,21,22,23|1,2,3,4,5,6,8,9,12,15,17,18,20,22,23|1,2,4,5,6,9,11,12,14,15,18,19,21,22,23|1,2,3,4,5,6,8,9,11,14,17,18,21,22,23|1,2,3,10,11,12,13,14,15,17,18,19,20,22,23|1,3,5,6,7,9,12,13,14,15,16,17,20,23,25|1,3,4,5,6,7,11,12,13,15,16,19,21,22,23|1,2,3,5,8,9,10,13,15,16,17,19,20,21,24|1,2,3,4,5,6,9,11,14,15,16,17,18,19,20|2,4,5,8,9,10,12,13,15,16,17,19,20,23,24|2,7,8,10,11,12,13,14,15,17,18,19,20,22,25|1,3,4,6,7,9,10,12,14,15,16,19,20,21,24|1,4,5,6,8,10,12,13,14,15,17,18,20,22,25|1,2,3,5,6,8,9,11,13,15,16,17,18,21,23|1,2,4,6,7,8,11,12,13,15,16,17,18,19,20|1,3,4,5,7,10,13,14,15,17,18,20,21,23,25|1,2,3,4,6,8,9,11,12,13,14,15,16,21,24|1,4,6,7,8,11,13,14,15,19,20,22,23,24,25|1,2,4,6,8,9,10,11,14,15,16,17,18,21,23|1,2,7,8,10,13,14,15,16,17,19,21,22,23,24|1,2,3,5,6,8,9,10,11,13,15,17,22,24,25|2,5,8,9,10,11,13,14,15,16,17,18,21,23,25|3,4,5,6,7,10,11,12,14,15,17,18,22,23,25|2,3,6,7,8,9,11,12,13,14,15,18,19,20,24|1,3,4,7,8,9,12,13,14,15,16,17,21,23,24|3,4,6,9,10,11,13,14,15,16,18,19,21,22,24|1,4,5,6,8,9,10,11,13,14,15,16,18,19,21|1,3,4,6,8,9,10,12,13,14,15,16,17,19,20|1,2,3,4,5,6,8,10,14,15,16,19,21,23,25|1,5,6,7,8,9,11,14,15,16,19,20,21,23,25|1,4,5,6,7,9,10,11,12,14,15,20,21,23,24|3,4,5,8,9,11,12,13,14,16,18,20,21,23,24|2,4,8,9,10,12,13,14,15,16,17,20,21,22,24|2,3,4,5,7,8,11,12,13,14,15,16,19,22,25|1,3,4,5,6,7,10,11,15,16,18,19,20,22,23|3,5,6,7,9,11,12,13,14,15,16,18,20,23,24|1,2,3,4,5,6,8,10,11,12,14,15,16,17,22|1,2,5,6,7,10,11,12,13,14,17,19,20,21,24|1,2,3,7,9,11,13,14,15,16,17,18,20,21,24|1,2,6,7,8,9,10,13,14,15,16,18,19,20,24|1,2,3,5,6,7,8,9,11,15,17,20,21,22,24|3,4,5,7,8,9,10,11,12,14,15,19,20,21,25|1,3,5,6,9,10,12,15,16,17,18,19,20,23,25|1,2,3,4,5,7,8,10,11,12,16,19,20,22,25|2,4,6,7,8,10,13,14,15,17,19,20,22,23,25|3,4,6,8,9,10,12,13,15,17,18,20,21,24,25|1,3,5,6,7,8,10,12,13,14,15,18,20,22,24|1,2,3,4,5,8,11,12,14,15,17,19,20,21,23|1,2,3,4,8,12,13,14,15,16,19,20,22,23,24|2,5,6,8,10,11,12,14,15,16,18,19,21,23,25|1,2,3,4,6,7,9,10,11,12,13,14,19,23,24|1,3,4,5,6,7,10,12,14,15,17,20,21,22,23|1,2,3,6,7,8,11,12,13,14,15,17,21,22,24|2,3,4,5,6,9,11,13,14,15,16,20,21,22,25|1,2,4,5,8,9,11,12,14,15,16,17,18,21,22|1,2,4,5,7,8,9,11,13,16,17,18,19,22,23|3,7,10,11,13,14,15,16,17,19,20,21,23,24,25|1,3,4,6,8,9,11,14,15,16,17,19,20,21,25|1,3,6,7,8,9,10,11,13,14,15,18,20,21,22|2,3,4,6,8,10,12,13,15,16,18,19,21,22,23|1,5,6,7,9,10,11,13,14,16,19,20,22,23,24|1,3,4,6,9,10,11,12,13,15,16,17,20,23,25|1,2,5,8,10,11,12,15,17,18,19,20,21,22,25|1,2,3,5,7,8,12,13,14,15,16,19,20,21,23|3,4,6,7,8,10,11,14,15,16,20,21,22,23,25|1,4,5,6,7,8,12,13,14,15,18,21,22,23,24|1,3,6,7,8,9,10,11,13,15,16,17,18,19,20|2,3,4,5,6,7,10,12,13,14,15,16,21,22,23|2,3,4,6,7,8,9,12,13,14,15,17,18,19,21|1,2,6,7,8,9,10,12,14,16,20,21,22,23,24|2,4,5,6,7,8,9,11,13,14,16,17,18,19,24|2,4,5,6,7,10,11,14,15,17,20,21,22,23,24|2,3,5,6,8,9,10,12,14,15,16,20,21,22,25|1,3,4,6,7,8,10,14,15,16,17,19,20,23,24|1,3,6,7,9,10,11,14,16,17,19,21,23,24,25|2,5,6,7,8,9,13,14,18,19,20,22,23,24,25|1,2,4,5,7,9,10,11,13,14,16,18,21,23,25|1,2,3,4,8,9,10,12,13,14,16,17,18,20,21|2,3,4,5,6,8,9,10,11,12,16,17,20,21,24|1,3,5,6,7,9,10,12,14,16,18,20,21,23,25|1,2,3,5,6,7,11,12,14,15,16,17,19,20,22|1,2,4,6,7,8,9,10,13,14,15,16,19,21,22|1,2,5,6,7,9,10,12,13,14,15,16,20,22,24|1,2,3,5,7,9,10,11,12,14,15,19,20,22,23|1,2,4,8,10,11,13,14,15,17,18,19,22,24,25|3,4,5,7,9,10,12,13,15,16,17,19,21,23,24|1,2,5,6,7,8,9,10,14,16,17,19,20,22,23|1,2,5,6,7,10,11,13,14,15,16,20,21,23,25|1,3,6,7,8,9,11,13,14,15,17,19,22,24,25|1,2,3,4,5,10,12,13,15,16,18,19,20,21,23|1,3,4,5,7,8,10,11,13,14,15,16,18,19,23|1,4,6,8,9,11,13,15,18,19,20,21,22,23,24".Split("|");
            // return jogos.ToList();
            return new List<string>();
        }

        private bool JogoEstaEntraASequenciaMaximaEMinima(List<int> numerosJogoEmAnalise)
        {
            int maiorSequenciaDoJogo = AcharMaiorSequenciaJogo(numerosJogoEmAnalise);

            if (maiorSequenciaDoJogo < JogosCaixa.TotalEmSequenciaMinima)
            {
                return false;
            }
            if (maiorSequenciaDoJogo > JogosCaixa.TotalEmSequenciaMaxima)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// Retorna se o intevalo do jogo não é a melhor opção da relação peso par ímpar.
        /// </summary>
        /// <param name="numerosJogoEmAnalise"></param>
        /// <returns></returns>
        private bool ParImparInvalido(List<int> numerosJogoEmAnalise)
        {
            var par = 0;
            var impar = 0;
            foreach (var n in numerosJogoEmAnalise)
            {
                if (n % 2 == 0)
                {
                    par++;
                }
                else
                {
                    impar++;
                }
            }

            var total = par + impar;
            var perc = par * 100 / total;

            if (perc <= 30 || perc >= 70)
            {
                return true;
            }

            return false;
        }

        public void CarregarHistoricoSequenciaMaximaMinima()
        {
            var dicSequencias = new Dictionary<int, int>();
            for (var i = 1; i < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher; i++)
            {
                dicSequencias.Add(i, 0);
            }
            var ultimoResultados = new List<string>();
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
                var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();

                int maiorSequenciaDoJogo = AcharMaiorSequenciaJogo(numerosJogoVerificar);

                var valor = dicSequencias.Select(s => s).Where(w => w.Key == maiorSequenciaDoJogo).Select(s => s.Value).First();
                dicSequencias.Remove(maiorSequenciaDoJogo);
                dicSequencias.Add(maiorSequenciaDoJogo, valor + 1);
            }
            JogosCaixa.HistoricoSequenciaJogo = dicSequencias;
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


        /// <summary>
        /// Localiza em que coluna de cada dezena está o número sorteado
        /// Verificar qual a incidencia de uma mesma coluna de dezena estar no mesmo jogo.
        /// </summary>
        public void CarregarIncidenciaRepeticaoColunaDezena()
        {
            var ultimoResultados = new List<string>();
            var totais = new Dictionary<int, int>();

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
                var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();
                totais = CarregaTotaisIncidenciaDezena(numerosJogoVerificar, totais);
            }
            JogosCaixa.RepeticoesColunaDezena = totais;

        }

        [Obsolete("Por enquanto esse metodo não é bom.")]
        public void ReorganizaResultadosConformeIncidenciaColuna()
        {
            return;

            if (!(JogosCaixa.TipoConcurso == Enuns.TipoConcurso.TimeMania || JogosCaixa.TipoConcurso == Enuns.TipoConcurso.MegaSena))
            {
                return;
            }

            List<string> numerosTransformados = new List<string>();
            var casas = JogosCaixa.DezenaMaximaPossivel / JogosCaixa.QuantidadeDezenasJogoMinimoNumerosEscolher;
            foreach (var checkS in JogosCaixa.JogosDaSorte)
            {
                Dictionary<int, int> totais = new Dictionary<int, int>();
                var numerosJogoVerificar = checkS.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();
                CarregaTotaisIncidenciaDezena(numerosJogoVerificar, totais);

                var totaisCarregados = new Dictionary<int, int>();
                for (var i = 0; i <= JogosCaixa.DezenaMaximaPossivel / 10; i++)
                {
                    totais.Add(i, 0);
                }

                foreach (var sn in numerosJogoVerificar)
                {
                    var snum = sn.ToString();
                    if (snum.Length == 1)
                    {
                        SetTotais(0, totais);
                    }
                    else
                    {
                        SetTotais(int.Parse(snum.Substring(0, 1)), totais);
                    }
                }

                List<int> numNew = new List<int>();
                foreach (var sn in numerosJogoVerificar)
                {
                    var casaItem = 0;
                    var snum = sn.ToString();
                    if (sn >= 10)
                    {
                        casaItem = int.Parse(snum.Substring(0, 1));
                    }

                    // um numero que deve ser trocado
                    if (totais.Where(w => w.Value >= 2 && w.Key == casaItem).Any())
                    {
                        SetTotais(casaItem, totais, -1);
                        // casa decimal que deve pertercer
                        var item = totais.OrderBy(o => o.Value).Select(s => s.Key).FirstOrDefault();

                        if (casaItem == 0)
                        {
                            snum = item.ToString() + snum;
                        }
                        else
                        {
                            snum = snum.Replace(casaItem.ToString(), item.ToString());
                        }
                        SetTotais(item, totais, 1);
                    }

                    var nn = int.Parse(snum);
                    if (nn > JogosCaixa.DezenaMaximaPossivel || nn < JogosCaixa.DezenaMinimaPossivel)
                    {
                        nn = AchaNumeroPremiado(nn, DateTime.Now.Second);
                    }
                    numNew.Add(nn);

                }
                numNew = numNew.OrderBy(o => o).Select(s => s).Distinct().ToList();
                if (numNew.Count() == JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
                {
                    numerosTransformados.Add(string.Join(',', numNew.OrderBy(o => o)));
                }
            }
            JogosCaixa.JogosDaSorte = numerosTransformados;
        }

        public Dictionary<int, int> CarregaTotaisIncidenciaDezena(List<int> numerosJogoVerificar, Dictionary<int, int> totais = null)
        {
            if (totais == null || totais.Count() == 0)
            {
                totais = new Dictionary<int, int>();
                for (var i = 0; i <= 9; i++)
                {
                    totais.Add(i, 0);
                }
            }

            foreach (var n in numerosJogoVerificar)
            {
                var key = 0;
                if (n <= 9)
                {
                    key = 0;
                }
                else
                {
                    var firstN = n.ToString().Substring(0, 1);
                    key = int.Parse(firstN);
                    SetTotais(key, totais);
                }


            }
            return totais;
        }

        private void SetTotais(int key, Dictionary<int, int> totais, int somar = 1)
        {
            var item = totais.Where(w => w.Key == key).First();
            var v = item.Value;
            totais.Remove(item.Key);
            totais.Add(item.Key, v + somar);
        }

        /// <summary>
        /// Todo: tem uma insidencia de sequencias númercas, ex
        /// Mega: 1,6,7,10,15,16
        /// Este jogo possui duas dezes em sequencia, e essa sequencia aparece duas vezes;
        /// Considerando o hsitórico podemos ver qual a sequencia que mais incide, ou seja 
        /// podemos ignorar jogos que esteja com sequncias fora de um determinado range
        /// </summary>
        public void CarregarSequenciaMaximaEMiniama()
        {
            var perTotal = JogosCaixa.HistoricoSequenciaJogo.Select(s => s.Value).Sum();
            List<int> rangeSequencia = new List<int>();
            int totalSeq = 0;

            var percentualIncidenciaSeq = 85;
            if (JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte)
            {
                percentualIncidenciaSeq = 95;
            }
            foreach (var item in JogosCaixa.HistoricoSequenciaJogo.OrderByDescending(o => o.Value))
            {
                totalSeq += item.Value;
                rangeSequencia.Add(item.Key);
                // se atingiu 80% dos jogos que mais saem, considerando a sequencia termina a lista


                if (perTotal > 0 && (totalSeq * 100 / perTotal) > percentualIncidenciaSeq)
                {
                    break;
                }
            }
            JogosCaixa.TotalEmSequenciaMinima = rangeSequencia.Select(s => s).Min();
            JogosCaixa.TotalEmSequenciaMaxima = rangeSequencia.Select(s => s).Max();
        }

        /// <summary>
        /// Encontro a maior sequencia em cada jogo, exemplo 1,2,4,5,6,8
        /// A maior sequencia é 4,5,6 = 3 dezenas
        /// </summary>
        /// <param name="numerosJogoVerificar"></param>
        /// <returns></returns>
        private int AcharMaiorSequenciaJogo(List<int> numerosJogoVerificar)
        {
            var totalSequencia = 1;
            var nseqAnterior = 0;
            var maiorSequenciaDoJogo = 0;
            foreach (var nseq in numerosJogoVerificar.OrderBy(o => o))
            {
                if (nseqAnterior + 1 == nseq && nseq != 1)
                {
                    totalSequencia++;
                }
                else
                {
                    if (totalSequencia > maiorSequenciaDoJogo)
                    {
                        maiorSequenciaDoJogo = totalSequencia;
                    }
                    totalSequencia = 1;
                }

                nseqAnterior = nseq;
            }
            return maiorSequenciaDoJogo;
        }

        public int AchaNumeroPremiado(int numero, int regra)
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
                    numero = numero - 5;
                    break;
                case 6:
                    numero = numero + 1;
                    break;
                case 7:
                    numero = numero + 2;
                    break;
                case 8:
                    numero = numero + 3;
                    break;
                case 9:
                    numero = numero + 4;
                    break;
                case 10:
                    numero = numero + 5;
                    break;
                case 11:
                    numero = numero + 6;
                    break;
                case 12:
                    numero = numero / 2 + 3;
                    break;
                case 13:
                    numero = numero / 2 - 3;
                    break;
                case 14:
                    numero = numero / 2 + 7;
                    break;
                case 15:
                    numero = numero * 2 - 11;
                    break;
                case 16:
                    numero = numero / 2 + 3;
                    break;
                case 17:
                    numero = numero - 7;
                    break;
                case 18:
                    numero = numero * 5 / 3;
                    break;
                case 19:
                    numero = numero * 5 / 4;
                    break;
                case 20:
                    numero = numero;
                    break;
                default:
                    numero = int.Parse(DateTime.Now.Millisecond.ToString().Substring(0, 2));
                    break;
            }

            if (numero > JogosCaixa.DezenaMaximaPossivel)
            {
                return numero / 2 + 1;
            }

            if (numero <= JogosCaixa.DezenaMinimaPossivel)
            {
                numero = (numero * -1) + (DateTime.Now.Second / 2);
            }

            if (JogosCaixa.NumerosIgnorarJogo.Contains(numero))
            {
                if (numero < 7)
                {
                    numero = numero + regra;
                    if (numero <= JogosCaixa.DezenaMinimaPossivel)
                    {
                        numero = (numero * -1) + (DateTime.Now.Second / 2);
                    }
                }
                else
                {
                    var nn = numero + regra / 2;
                    if (nn >= JogosCaixa.DezenaMaximaPossivel)
                    {
                        numero = JogosCaixa.DezenaMaximaPossivel;
                    }
                    else
                    {
                        numero = nn;
                    }
                }
            }

            if (numero < 1)
            {
                numero = 1;
            }

            if (numero > JogosCaixa.DezenaMaximaPossivel)
            {
                return JogosCaixa.DezenaMaximaPossivel;
            }

            return numero;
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

        private List<string> TesteVerificacaoResultado()
        {
            var MensagensTeste = new List<string>();
            foreach (var sEmVerificacao in JogosCaixa.JogosDaSorte)
            {
                var numeroVerificar = sEmVerificacao.Split(',').Select(Int32.Parse).ToList();
                foreach (var sCheck in JogosCaixa.JogosDaSorte.Where(w => w != sEmVerificacao))
                {
                    var numerosCheck = sCheck.Split(',').Select(Int32.Parse).ToList();
                    if (numerosCheck.Where(w => numeroVerificar.Contains(w)).Count() > JogosCaixa.QuantidadeDezenasRepetidasSemPremio)
                    {
                        MensagensTeste.Add($"Jogos {sEmVerificacao} e {sCheck} contém mais de {JogosCaixa.QuantidadeDezenasRepetidasSemPremio} repetidos");
                    }
                }
            }
            return MensagensTeste;
        }

        /// <summary>
        /// Se é válido considerando os números do ultimo sorteio.
        /// </summary>
        /// <param name="jogo"></param>
        /// <returns></returns>
        public bool UltimosSorteios(string jogo)
        {
            var itensJaJogados = JogosSimilaresOuJaCadastrados();

            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);

            if (historicoSorteios.Contains(jogo))
            {
                return false;
            }

            if (itensJaJogados.Contains(jogo))
            {
                return false;
            }
            return true;
        }

        public bool UltimosSorteiosJogoDosAnimais(string jogo)
        {
            var itensJaJogados = JogosSimilaresOuJaCadastrados();

            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa).Distinct();

            if (historicoSorteios.Contains(jogo))
            {
                return false;
            }

            if (itensJaJogados.Contains(jogo))
            {
                return false;
            }
            return true;
        }
    }
}

