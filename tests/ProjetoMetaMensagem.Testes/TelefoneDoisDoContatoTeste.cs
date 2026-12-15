using ProjetoMetaMensagem.Dominio.UseCases.Contato.AlteraContato;
using ProjetoMetaMensagem.Dominio.UseCases.Contato.CriaContato;
using Xunit;

namespace ProjetoMetaMensagem.Testes;

// Contato com dois numeros (ex: empresa de dois socios, marido e mulher): o disparo sai para os
// dois, mas a cobranca e uma so. O que estes testes protegem: o cadastro, que e onde um segundo
// numero errado viraria mensagem duplicada no mesmo WhatsApp.
public class TelefoneDoisDoContatoTeste
{
    private static CriaContatoCommand Criacao(string telefone, string? telefone2) => new()
    {
        UsuarioId = Guid.NewGuid(),
        EmpresaId = Guid.NewGuid(),
        Telefone = telefone,
        Telefone2 = telefone2
    };

    private static AlteraContatoCommand Alteracao(string telefone, string? telefone2) => new()
    {
        Id = Guid.NewGuid(),
        UsuarioId = Guid.NewGuid(),
        EmpresaId = Guid.NewGuid(),
        Telefone = telefone,
        Telefone2 = telefone2
    };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5511988888888")]
    public void Aceita_contato_sem_ou_com_segundo_numero(string? telefone2)
    {
        Assert.True(new CriaContatoValidator().Validate(Criacao("5511999999999", telefone2)).IsValid);
        Assert.True(new AlteraContatoValidator().Validate(Alteracao("5511999999999", telefone2)).IsValid);
    }

    [Theory]
    [InlineData("5511999999999")]
    // Mesmo numero escrito sem o 55: a Meta entrega nos dois casos no mesmo WhatsApp, e o
    // cliente receberia a mensagem duas vezes.
    [InlineData("11999999999")]
    [InlineData("+55 (11) 99999-9999")]
    [InlineData("1155999999999")] // 55 depois do DDD
    [InlineData("551199999999")] // sem o 9
    public void Recusa_segundo_numero_igual_ao_principal(string telefone2)
    {
        var criacao = new CriaContatoValidator().Validate(Criacao("5511999999999", telefone2));
        var alteracao = new AlteraContatoValidator().Validate(Alteracao("5511999999999", telefone2));

        Assert.Contains(criacao.Errors, e => e.ErrorMessage.Contains("telefone 2 não pode ser igual"));
        Assert.Contains(alteracao.Errors, e => e.ErrorMessage.Contains("telefone 2 não pode ser igual"));
    }

    [Theory]
    [InlineData("1155999999999", "5511999999999")]
    [InlineData("+11 55 99999-9999", "5511999999999")]
    [InlineData("5511999999999", "5511999999999")]
    [InlineData("11999999999", "5511999999999")]
    [InlineData("11559999999", "5511559999999")] // 11 digitos: DDD 11 + numero, nao ha 55 invertido
    [InlineData("55999998888", "5555999998888")] // DDD 55 (RS) sem o codigo do pais
    [InlineData("5555999998888", "5555999998888")]
    public void Numero_sai_para_a_Meta_com_o_55_na_frente(string cadastrado, string esperado)
    {
        Assert.Equal(esperado, Dominio.Helpers.TelefoneHelper.FormatarParaMeta(cadastrado));
    }

    [Fact]
    public void Cadastro_com_55_invertido_e_gravado_corrigido_e_casa_com_a_resposta_do_cliente()
    {
        var contato = new Dominio.Entidades.Contato(Criacao("1155999999999", "1155988888888"));
        Assert.Equal("5511999999999", contato.Telefone);
        Assert.Equal("5511988888888", contato.Telefone2);

        // Cadastro antigo ainda gravado invertido: a resposta do cliente tem de achar o contato.
        Assert.Contains("1155999999999", Dominio.Helpers.TelefoneHelper.VariantesParaBusca("5511999999999"));
    }

    [Fact]
    public void Telefone2_em_branco_vira_nulo_no_contato()
    {
        // Gravar "" faria o disparo tentar enviar para um numero vazio.
        Assert.Null(new Dominio.Entidades.Contato(Criacao("5511999999999", "   ")).Telefone2);
        Assert.Equal("5511988888888", new Dominio.Entidades.Contato(Alteracao("5511999999999", " 5511988888888 ")).Telefone2);
    }
}
