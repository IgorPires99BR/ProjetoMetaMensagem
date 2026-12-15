using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.ListaMensagemRecebida
{
    public class ListaMensagemRecebidaResult
    {
        public List<ItemMensagemChatDto> Mensagens { get; set; } = new();
    }

    public class ItemMensagemChatDto
    {
        public Guid Id { get; set; }

        /// <summary>
        /// Define a origem da mensagem para o layout do Angular ('user', 'bot' ou 'step')
        /// </summary>
        public string From { get; set; } = string.Empty;

        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// Data e hora de Brasília em string (dd/MM/yyyy HH:mm) para exibição direta nos balões do chat
        /// </summary>
        public string Time { get; set; } = string.Empty;

        /// <summary>
        /// Identificador da mensagem na Meta (wamid), usado pra casar com o status de entrega. Nulo para mensagens recebidas.
        /// </summary>
        public string? Wamid { get; set; }

        /// <summary>
        /// Status de entrega (sent/delivered/read/failed) do disparo. Nulo para mensagens recebidas.
        /// </summary>
        public string? Status { get; set; }

        /// <summary>
        /// Motivo detalhado quando Status = "failed". Nulo para mensagens recebidas ou sem falha.
        /// </summary>
        public string? Erro { get; set; }

        /// <summary>
        /// Id da mídia na Meta (quando a mensagem é imagem/áudio/documento). Usado pelo front pra montar a URL de proxy.
        /// </summary>
        public string? MidiaId { get; set; }

        /// <summary>
        /// Tipo da mídia (image/audio/document). Nulo para mensagens de texto.
        /// </summary>
        public string? TipoMidia { get; set; }

        /// <summary>
        /// Cabeçalho, rodapé e botões quando a mensagem é um template. Nulo para texto livre e recebidas.
        /// </summary>
        public Helpers.MensagemFormatter.TemplateChatDto? Template { get; set; }
    }
}
