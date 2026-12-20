using System;
using BolaoVille.Controllers;
using BolaoVille.Domain.Auditoria;

namespace BolaoVille.Tests;

/// <summary>Aviso, depois da entrada, das tentativas com senha incorreta.</summary>
public class AvisoSenhasIncorretasTests
{
    private static RegistroAlteracao Tentativa(int hora, string? ip) =>
        new() { Acao = AcaoAdmin.SenhaIncorreta, RegistradoEm = new DateTime(2026, 12, 19, hora, 30, 0, DateTimeKind.Utc), Ip = ip };

    [Fact]
    public void Uma_tentativa_mostra_o_ip_e_o_horario_de_brasilia()
    {
        var aviso = AcessoController.AvisoSenhasIncorretas(new[] { Tentativa(11, "203.0.113.7") });

        Assert.StartsWith("1 tentativa de entrar com senha incorreta desde a última entrada (a mais recente em 19/12/2026 08:30, do IP 203.0.113.7).", aviso);
    }

    [Fact]
    public void Varias_de_ips_diferentes_dizem_quantos_ips()
    {
        var aviso = AcessoController.AvisoSenhasIncorretas(new[] { Tentativa(12, "203.0.113.7"), Tentativa(11, "198.51.100.2"), Tentativa(10, null) });

        Assert.StartsWith("3 tentativas de entrar com senha incorreta desde a última entrada (a mais recente em 19/12/2026 09:30, de 2 IPs diferentes).", aviso);
    }
}
