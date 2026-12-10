using ProjetoMetaMensagem.Dominio.Helpers;
using Xunit;

namespace ProjetoMetaMensagem.Testes
{
    // Resposta livre do Chat vai para o numero com que o cliente escreveu (wa_id da Meta).
    public class DestinoDaRespostaTeste
    {
        [Fact]
        public void Cadastro_com_9_e_cliente_escreveu_sem_9_responde_sem_9()
            => Assert.Equal("552186329174", TelefoneHelper.DestinoDaResposta("5521986329174", "552186329174"));

        [Fact]
        public void Mesmo_numero_mantem()
            => Assert.Equal("5521986329174", TelefoneHelper.DestinoDaResposta("5521986329174", "5521986329174"));

        [Fact]
        public void Sem_mensagem_recebida_usa_cadastro()
            => Assert.Equal("5521986329174", TelefoneHelper.DestinoDaResposta("5521986329174", null));

        [Fact]
        public void Remetente_de_outro_numero_e_ignorado()
            => Assert.Equal("5521986329174", TelefoneHelper.DestinoDaResposta("5521986329174", "5531997856679"));

        [Fact]
        public void Cadastro_formatado_tambem_casa()
            => Assert.Equal("552186329174", TelefoneHelper.DestinoDaResposta("+55 (21) 98632-9174", "552186329174"));
    }
}
