using System;
using BolaoBigode.Data;
using Npgsql;

namespace BolaoBigode.Tests;

public class ConexaoBancoTests
{
    [Fact]
    public void Converte_a_url_do_railway_para_connection_string()
    {
        var conexao = new NpgsqlConnectionStringBuilder(
            ConexaoBanco.DeUrl("postgresql://postgres:s%40nha:forte@postgres.railway.internal:5433/railway"));

        Assert.Equal("postgres.railway.internal", conexao.Host);
        Assert.Equal(5433, conexao.Port);
        Assert.Equal("railway", conexao.Database);
        Assert.Equal("postgres", conexao.Username);
        Assert.Equal("s@nha:forte", conexao.Password);
    }

    [Fact]
    public void Usa_a_porta_padrao_e_repassa_o_sslmode()
    {
        var conexao = new NpgsqlConnectionStringBuilder(
            ConexaoBanco.DeUrl("postgres://u:p@banco.exemplo.com/bolao?sslmode=require"));

        Assert.Equal(5432, conexao.Port);
        Assert.Equal(SslMode.Require, conexao.SslMode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Url_vazia_retorna_nulo(string url)
    {
        Assert.Null(ConexaoBanco.DeUrl(url));
    }

    [Theory]
    [InlineData("mysql://u:p@host/banco")]
    [InlineData("Host=localhost;Database=bolao")]
    public void Url_que_nao_e_do_postgres_gera_erro(string url)
    {
        Assert.Throws<FormatException>(() => ConexaoBanco.DeUrl(url));
    }
}
