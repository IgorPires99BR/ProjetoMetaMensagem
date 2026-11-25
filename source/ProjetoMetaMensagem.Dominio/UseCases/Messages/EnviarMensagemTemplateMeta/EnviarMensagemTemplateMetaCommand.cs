using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;

namespace ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemTemplateMeta
{
    public class EnviarMensagemTemplateMetaCommand : IRequest<Response<EnviarMensagemTemplateMetaResult>>
    {
        public Guid IdEmpresa { get; set; }
        public string Telefone { get; set; }
        public string NomeTemplate { get; set; }
        public string Idioma { get; set; } = "pt_BR";
        public Guid ContatoId { get; set; }
        public Guid? TemplateId { get; set; }
        public Guid EmpresaId { get; set; }
        // ADICIONE ESTE CAMPO PARA SUPORTAR AS MÍDIAS DE HEADER (IMAGEM, VÍDEO, DOCUMENTO)
        public string? ParametroHeaderMediaUrl { get; set; }
        public List<string> ParametrosBody { get; set; } = new List<string>();
        public List<string> ParametrosButton { get; set; } = new List<string>();

        // Sempre fixado por quem monta o command (controller, worker ou service) -- ver
        // OrigemDisparo. Nao vem do corpo da requisicao nesta rota.
        public string Origem { get; set; } = ProjetoMetaMensagem.Dominio.Common.OrigemDisparo.DisparadorDeMensagem;

        // Do token, preenchido pelo controller: aparece no relatorio de mensagens. Nulo nos envios automaticos.
        public Guid? UsuarioIdSolicitante { get; set; }
    }
}
