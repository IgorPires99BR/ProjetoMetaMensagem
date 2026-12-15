using Microsoft.Extensions.Logging;
using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Help.Error;
using ProjetoMetaMensagem.Dominio.Helpers.MensagemFormatter;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using ProjetoMetaMensagem.Dominio.Servicos;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.UseCases.MensagemRecebida.ListaMensagemRecebida
{
    public class ListaMensagemRecebidaHandler : IRequestHandler<ListaMensagemRecebidaCommand, Response<ListaMensagemRecebidaResult>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<ListaMensagemRecebidaHandler> _logger;

        public ListaMensagemRecebidaHandler(IUnitOfWork unitOfWork, ILogger<ListaMensagemRecebidaHandler> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<Response<ListaMensagemRecebidaResult>> Handle(ListaMensagemRecebidaCommand command)
        {
            var response = new Response<ListaMensagemRecebidaResult>();

            try
            {
                var validator = new ListaMensagemRecebidaValidator();
                var validateResult = validator.Validate(command);

                if (!validateResult.IsValid)
                {
                    response.AddErros(validateResult.Errors.ToCustomValidationFailure());
                    return response;
                }

                // Busca ja unificada e paginada no banco (MensagemRecebida + HistoricoDisparo
                // numa unica ordenacao por data) -- paginar cada tabela separado e juntar depois
                // (como era antes) desalinhava a conversa: um flow manda varias mensagens pra
                // cada resposta do cliente, entao os dois cursores de paginacao andavam em
                // ritmos diferentes e a conversa aparecia fora de ordem ao rolar pra cima.
                var itens = await _unitOfWork.MensagemRecebida
                    .ListarConversaUnificadaPaginada(command.EmpresaId, command.ContatoId, command.Pagina, command.TamanhoPagina);

                // Uma consulta por pagina, so se houver template nela: a empresa tem poucos modelos.
                var templatesPorId = new Dictionary<Guid, Entidades.Template>();
                if (itens.Any(x => x.TemplateId.HasValue))
                {
                    templatesPorId = (await _unitOfWork.Template.ObterPorEmpresa(command.EmpresaId))
                        .GroupBy(t => t.Id)
                        .ToDictionary(g => g.Key, g => g.First());
                }

                // A busca vem desc (mais recente primeiro, pra paginacao); devolve em ordem
                // cronologica (asc) pro chat renderizar de cima pra baixo.
                var resultadoDto = itens
                    .OrderBy(x => x.Data)
                    .Select(x => new ItemMensagemChatDto
                    {
                        Id = x.Id,
                        From = x.Origem,
                        Text = x.Origem == "bot" ? MensagemFormatter.FormatarConteudo(x.Texto) : (x.Texto ?? string.Empty),
                        Time = HorarioBrasilia.DoServidorParaBrasilia(x.Data).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                        Wamid = x.Wamid,
                        Status = x.Status,
                        Erro = x.Erro,
                        MidiaId = x.MidiaId,
                        TipoMidia = x.TipoMidia,
                        Template = x.TemplateId.HasValue
                            ? TemplateNoChat.Montar(templatesPorId.GetValueOrDefault(x.TemplateId.Value), x.PayloadEnvio)
                            : null
                    })
                    .ToList();

                var resultFinal = new ListaMensagemRecebidaResult { Mensagens = resultadoDto };
                response.AddValue(resultFinal);
            }
            catch (Exception ex)
            {
                response.AddErroServico(ex, _logger, nameof(ListaMensagemRecebidaHandler));
            }

            return response;
        }
    }
}
