using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Enums;
using ProjetoMetaMensagem.Dominio.Helpers.MensagemFormatter;
using Xunit;

namespace ProjetoMetaMensagem.Testes;

// O chat mostrava o template so com o corpo: sem o QR do Pix no topo e sem o botao "Pagar com Pix".
public class TemplateNoChatTeste
{
    private static Template TemplateDeCobranca() => new()
    {
        Componentes = new()
        {
            new TemplateComponenteDto { Tipo = TipoComponenteTemplate.Header, FormatMidia = TipoMidiaTemplate.Image },
            new TemplateComponenteDto { Tipo = TipoComponenteTemplate.Body, Texto = "Olá {{1}}" },
            new TemplateComponenteDto { Tipo = TipoComponenteTemplate.Footer, Texto = "Sebrecon" },
            new TemplateComponenteDto
            {
                Tipo = TipoComponenteTemplate.Buttons,
                Botoes = new()
                {
                    new TemplateBotaoDto { Tipo = TipoBotaoTemplate.Url, Texto = "Pagar com Pix", Url = "https://api.teste/pix/{{1}}" },
                    new TemplateBotaoDto { Tipo = TipoBotaoTemplate.PhoneNumber, Texto = "Ligar", NumeroTelefone = "+551140000000" },
                    new TemplateBotaoDto { Tipo = TipoBotaoTemplate.QuickReply, Texto = "Já paguei" }
                }
            }
        }
    };

    // Formato que o lote grava em PayloadEnvio (TemplateDataRequest serializado).
    private const string PayloadDoLote = @"{
        ""name"": ""cobranca"", ""language"": { ""code"": ""pt_BR"" },
        ""components"": [
            { ""type"": ""header"", ""parameters"": [ { ""type"": ""image"", ""image"": { ""link"": ""https://api.teste/pix/abc123/qrcode.png"" } } ] },
            { ""type"": ""body"", ""parameters"": [ { ""type"": ""text"", ""text"": ""Maria"" } ] },
            { ""type"": ""button"", ""sub_type"": ""url"", ""index"": ""0"", ""parameters"": [ { ""type"": ""text"", ""text"": ""abc123"" } ] }
        ] }";

    [Fact]
    public void Template_enviado_traz_a_imagem_do_cabecalho_o_rodape_e_o_link_do_botao_do_cliente()
    {
        var dto = TemplateNoChat.Montar(TemplateDeCobranca(), PayloadDoLote)!;

        Assert.Equal("IMAGE", dto.TipoCabecalho);
        Assert.Equal("https://api.teste/pix/abc123/qrcode.png", dto.UrlMidiaCabecalho);
        Assert.Equal("Sebrecon", dto.Rodape);
        Assert.Equal(3, dto.Botoes.Count);
        Assert.Equal("https://api.teste/pix/abc123", dto.Botoes[0].Url);
        Assert.Equal(("PHONE_NUMBER", "+551140000000"), (dto.Botoes[1].Tipo, dto.Botoes[1].Telefone));
        Assert.Equal("QUICK_REPLY", dto.Botoes[2].Tipo);
    }

    [Fact]
    public void Sem_payload_gravado_o_botao_dinamico_aparece_sem_link_em_vez_de_com_link_quebrado()
    {
        var dto = TemplateNoChat.Montar(TemplateDeCobranca(), null)!;

        Assert.Null(dto.UrlMidiaCabecalho);
        Assert.Null(dto.Botoes[0].Url);
        Assert.Equal("Pagar com Pix", dto.Botoes[0].Texto);
    }

    [Fact]
    public void Payload_invalido_nao_derruba_a_conversa()
    {
        var dto = TemplateNoChat.Montar(TemplateDeCobranca(), "{ isto nao e json");

        Assert.NotNull(dto);
        Assert.Null(dto!.UrlMidiaCabecalho);
    }

    [Fact]
    public void Template_apagado_nao_monta_nada()
    {
        Assert.Null(TemplateNoChat.Montar(null, PayloadDoLote));
    }
}
