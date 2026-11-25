using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Help.Error;
using ProjetoMetaMensagem.Dominio.Helpers.HTMLHelper;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using ProjetoMetaMensagem.Dominio.UseCases.Webhook.CriaWebhook;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.UseCases.Webhook.RecebeMensagemWebhook
{
    public class RecebeMensagemWebhookHandler : IRequestHandler<RecebeMensagemWebhookCommand, Response<RecebeMensagemWebhookResult>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IFlowOrchestratorService _flowOrchestratorService;
        private readonly IWebhookDispatcherService _webhookDispatcherService;
        private readonly ILogger<RecebeMensagemWebhookHandler> _logger;

        public RecebeMensagemWebhookHandler(IUnitOfWork unitOfWork, IFlowOrchestratorService flowOrchestratorService, IWebhookDispatcherService webhookDispatcherService, ILogger<RecebeMensagemWebhookHandler> logger)
        {
            _unitOfWork = unitOfWork;
            _flowOrchestratorService = flowOrchestratorService;
            _webhookDispatcherService = webhookDispatcherService;
            _logger = logger;
        }

        public async Task<Response<RecebeMensagemWebhookResult>> Handle(RecebeMensagemWebhookCommand command)
        {
            var response = new Response<RecebeMensagemWebhookResult>();

            try
            {
                var validator = new RecebeMensagemWebhookValidator();
                var validateResult = validator.Validate(command);

                if (!validateResult.IsValid)
                {
                    response.AddErros(validateResult.Errors.ToCustomValidationFailure());
                    return response;
                }

                if (command.Entry == null || !command.Entry.Any()) return response;

                var mensagensParaSalvar = new List<Entidades.MensagemRecebida>();
                var statusAtualizados = new List<StatusAtualizadoBroadcastDto>();

                foreach (var entry in command.Entry)
                {
                    if (entry.Changes == null) continue;

                    foreach (var change in entry.Changes)
                    {
                        var metadata = change.Value?.Metadata;
                        if (string.IsNullOrEmpty(metadata?.PhoneNumberId)) continue;

                        // Numero especifico que recebeu o evento (empresas podem ter mais de um
                        // numero conectado). Usado tanto pra achar a empresa quanto pra responder
                        // pelo mesmo numero no Flow.
                        var numeroOrigem = await _unitOfWork.Numero.ObterPorInstanciaId(metadata.PhoneNumberId);

                        // Resolve a empresa preferencialmente pelo Numero (funciona pra qualquer
                        // numero da empresa, nao so o "principal"). Cai pro Empresa.PhoneNumberId
                        // so quando a empresa nunca cadastrou um Numero com esse InstanciaId --
                        // sem esse fallback, empresas antigas que so tem PhoneNumberId direto na
                        // Empresa (sem linha em Numero) parariam de receber mensagens.
                        Guid? empresaDoNumero = null;
                        if (numeroOrigem != null)
                        {
                            var usuarioDoNumero = await _unitOfWork.Usuario.ObterPorId(numeroOrigem.UsuarioId);
                            empresaDoNumero = usuarioDoNumero?.EmpresaId;
                        }

                        // A Meta so diz qual numero recebeu, e varias empresas podem dividir o mesmo
                        // numero. A primeira da lista e a dona; a de cada evento e decidida abaixo.
                        var empresasDoNumero = await _unitOfWork.Empresa.ObterTodasPorPhoneNumberId(metadata.PhoneNumberId);
                        if (empresaDoNumero.HasValue)
                        {
                            empresasDoNumero.Remove(empresaDoNumero.Value);
                            empresasDoNumero.Insert(0, empresaDoNumero.Value);
                        }

                        // Se não encontrar uma empresa cadastrada para esse PhoneNumberId, pula o processamento
                        if (empresasDoNumero.Count == 0) continue;

                        var empresaDona = empresasDoNumero[0];

                        // Processa os statuses de entrega (sent/delivered/read/failed) do disparo
                        if (change.Value?.Statuses != null && change.Value.Statuses.Any())
                        {
                            foreach (var statusMeta in change.Value.Statuses)
                            {
                                if (string.IsNullOrEmpty(statusMeta.Id) || string.IsNullOrEmpty(statusMeta.Status)) continue;

                                string? erroDetalhado = null;
                                if (statusMeta.Status == "failed" && statusMeta.Errors != null && statusMeta.Errors.Any())
                                {
                                    var primeiroErro = statusMeta.Errors.First();
                                    erroDetalhado = $"({primeiroErro.Code}) {primeiroErro.Title}: {primeiroErro.ErrorData?.Details ?? primeiroErro.Message}";
                                    _logger.LogWarning("Falha na entrega da mensagem {Wamid}: {Erro}", statusMeta.Id, erroDetalhado);
                                }

                                await _unitOfWork.HistoricoDisparo.AtualizarStatusEntregaPorWamid(statusMeta.Id, statusMeta.Status, erroDetalhado);

                                // O status e de quem enviou, nao da dona do numero.
                                var empresaDoStatus = empresaDona;
                                if (empresasDoNumero.Count > 1)
                                {
                                    var enviado = await _unitOfWork.HistoricoDisparo.ObterPorWamidMeta(statusMeta.Id);
                                    if (enviado != null && empresasDoNumero.Contains(enviado.EmpresaId))
                                        empresaDoStatus = enviado.EmpresaId;
                                }

                                var statusDto = new StatusAtualizadoBroadcastDto
                                {
                                    WamidMeta = statusMeta.Id,
                                    Status = statusMeta.Status,
                                    EmpresaId = empresaDoStatus,
                                    Erro = erroDetalhado
                                };
                                statusAtualizados.Add(statusDto);

                                // Dispara pros webhooks configurados pelo tenant, isolado em
                                // try/catch proprio pelo mesmo motivo do Flow logo abaixo: um
                                // webhook de terceiro fora do ar nao pode derrubar o processamento
                                // do evento da Meta.
                                try
                                {
                                    await _webhookDispatcherService.Disparar("status_atualizado", statusDto, empresaDoStatus);
                                }
                                catch (Exception exWebhook)
                                {
                                    _logger.LogError(exWebhook, "Falha ao disparar webhooks configurados para status_atualizado (wamid {Wamid})", statusMeta.Id);
                                }
                            }
                        }

                        if (change.Value?.Messages == null || !change.Value.Messages.Any()) continue;

                        // Numero da propria empresa que recebeu o evento (digitos apenas), usado
                        // abaixo pra detectar mensagens "ecoadas" pelo WhatsApp Business App em
                        // clientes com Coexistencia ativa -- sem isso, uma resposta que o atendente
                        // manda pelo celular chega aqui pelo webhook igual a uma mensagem do cliente
                        // e aparece do lado errado no chat (como se o cliente tivesse mandado).
                        var numeroDaEmpresa = new string((metadata.DisplayPhoneNumber ?? "").Where(char.IsDigit).ToArray());

                        foreach (var msgMeta in change.Value.Messages)
                        {
                            if (string.IsNullOrEmpty(msgMeta.From)) continue;

                            // A Meta reentrega o mesmo webhook em alguns cenarios (timeout,
                            // retry de rede). Sem esta checagem o Flow processava a mesma
                            // mensagem do cliente duas vezes -- visto ao vivo com um lead real
                            // do anuncio: duas conversas criadas e a mesma pergunta enviada
                            // duas vezes pro mesmo cliente.
                            // Em todas as empresas do numero: a reentrega pode chegar depois de outro
                            // envio e ser atribuida a outra empresa, que nao a teria visto.
                            if (!string.IsNullOrEmpty(msgMeta.Id) && await JaProcessadaAsync(empresasDoNumero, msgMeta.Id))
                            {
                                _logger.LogInformation("Webhook duplicado ignorado (wamid {Wamid} ja processado)", msgMeta.Id);
                                continue;
                            }

                            var remetenteNormalizado = new string(msgMeta.From.Where(char.IsDigit).ToArray());
                            if (!string.IsNullOrEmpty(numeroDaEmpresa) && remetenteNormalizado == numeroDaEmpresa)
                            {
                                // Mensagem enviada pelo proprio numero da empresa (ex: atendente
                                // respondeu direto pelo app) -- nao e uma mensagem recebida do
                                // cliente, entao nao processa aqui. TODO: capturar isso no
                                // historico de disparo pra aparecer do lado certo no chat.
                                continue;
                            }

                            var empresaId = await ResolverEmpresaDaMensagemAsync(empresasDoNumero, msgMeta);

                            // Busca o contato se existir, mas não bloqueia caso não exista
                            var contato = await _unitOfWork.Contato.ObterPorTelefone(empresaId, msgMeta.From);

                            // Quem manda mensagem e nao esta na base vira contato aqui.
                            //
                            // Sem isto, dois furos: o flow so rodava pra contato conhecido -- e
                            // lead de anuncio e, por definicao, desconhecido, entao ele escrevia e
                            // NAO recebia resposta nenhuma -- e a conversa aparecia no chat sem
                            // nome, so com o telefone. O nome vem do perfil do WhatsApp.
                            if (contato == null)
                            {
                                contato = await CriarContatoDoRemetenteAsync(
                                    empresaId,
                                    msgMeta.From,
                                    change.Value.Contacts?.FirstOrDefault()?.Profile?.Name);
                            }
                            else
                            {
                                await PreencherNomeDoPerfilAsync(contato, change.Value.Contacts?.FirstOrDefault()?.Profile?.Name);
                            }

                            var novaMensagem = new Entidades.MensagemRecebida
                            {
                                Id = Guid.NewGuid(),
                                EmpresaId = empresaId,
                                TelefoneRemetente = msgMeta.From,
                                Tipo = "recebida",
                                Lida = false,
                                ContatoId = contato?.Id, // Mantém null se o contato não existir no banco
                                FlowId = null,
                                WamidRecebido = msgMeta.Id,
                                // Todo o resto do sistema grava DateTime.Now (hora local). Gravar
                                // UTC so aqui fazia a mensagem recebida aparecer 3h no futuro no
                                // chat e no relatorio, bagunçar a ordenação da lista unificada e
                                // quebrar o "tempo relativo", que calculava diferença negativa.
                                DataRecebimento = DateTime.Now
                            };

                            // Define o conteúdo conforme o tipo de mensagem
                            if (msgMeta.Type == "text" && msgMeta.Text != null)
                            {
                                novaMensagem.Conteudo = msgMeta.Text.Body ?? string.Empty;
                            }
                            else if (msgMeta.Type == "image" && msgMeta.Image != null)
                            {
                                novaMensagem.MidiaId = msgMeta.Image.Id;
                                novaMensagem.TipoMidia = "image";
                                novaMensagem.Conteudo = TextoOu(msgMeta.Image.Caption, "[Imagem]");
                            }
                            else if (msgMeta.Type == "video" && msgMeta.Video != null)
                            {
                                novaMensagem.MidiaId = msgMeta.Video.Id;
                                novaMensagem.TipoMidia = "video";
                                novaMensagem.Conteudo = TextoOu(msgMeta.Video.Caption, "[Vídeo]");
                            }
                            else if (msgMeta.Type == "sticker" && msgMeta.Sticker != null)
                            {
                                novaMensagem.MidiaId = msgMeta.Sticker.Id;
                                novaMensagem.TipoMidia = "sticker";
                                novaMensagem.Conteudo = "[Figurinha]";
                            }
                            else if (msgMeta.Type == "audio" && msgMeta.Audio != null)
                            {
                                novaMensagem.MidiaId = msgMeta.Audio.Id;
                                novaMensagem.TipoMidia = "audio";
                                novaMensagem.Conteudo = "[Áudio]";
                            }
                            else if (msgMeta.Type == "document" && msgMeta.Document != null)
                            {
                                novaMensagem.MidiaId = msgMeta.Document.Id;
                                novaMensagem.TipoMidia = "document";
                                // Primeira linha = nome do arquivo (o chat usa no link), depois a legenda.
                                var legenda = string.IsNullOrWhiteSpace(msgMeta.Document.Caption) ? "" : "\n" + msgMeta.Document.Caption!.Trim();
                                novaMensagem.Conteudo = TextoOu(msgMeta.Document.Filename, "[Documento]") + legenda;
                            }
                            else if (msgMeta.Type == "button" && msgMeta.Button != null)
                            {
                                // O cliente tocou num botao do template: pro sistema isso e
                                // texto normal, e e assim que o flow reconhece a resposta dele.
                                novaMensagem.Conteudo = msgMeta.Button.Text ?? msgMeta.Button.Payload ?? string.Empty;
                            }
                            else if (msgMeta.Type == "interactive" && msgMeta.Interactive != null)
                            {
                                novaMensagem.Conteudo =
                                    msgMeta.Interactive.ButtonReply?.Title
                                    ?? msgMeta.Interactive.ListReply?.Title
                                    ?? string.Empty;
                            }
                            else
                            {
                                novaMensagem.Conteudo = $"[Mídia do tipo {msgMeta.Type}]";
                            }

                            mensagensParaSalvar.Add(novaMensagem);

                            // Chegou por anuncio Click-to-WhatsApp: guarda de qual anuncio veio.
                            // A Meta so manda o referral na PRIMEIRA mensagem da pessoa -- se
                            // passar batido aqui, nao ha como creditar a venda ao anuncio depois.
                            if (msgMeta.Referral != null && !string.IsNullOrWhiteSpace(msgMeta.From))
                            {
                                try
                                {
                                    await _unitOfWork.OrigemLead.Incluir(new Entidades.OrigemLead
                                    {
                                        EmpresaId = empresaId,
                                        ContatoId = contato?.Id,
                                        Telefone = msgMeta.From!,
                                        CtwaClid = msgMeta.Referral.CtwaClid,
                                        SourceId = msgMeta.Referral.SourceId,
                                        SourceType = msgMeta.Referral.SourceType,
                                        SourceUrl = msgMeta.Referral.SourceUrl,
                                        Headline = msgMeta.Referral.Headline,
                                        Corpo = msgMeta.Referral.Body
                                    });

                                    _logger.LogInformation(
                                        "Lead veio do anuncio {SourceId} (tipo {SourceType})",
                                        msgMeta.Referral.SourceId, msgMeta.Referral.SourceType);
                                }
                                catch (Exception exOrigem)
                                {
                                    // Mesmo isolamento do resto: perder a origem e ruim, perder a
                                    // mensagem do cliente e pior.
                                    _logger.LogError(exOrigem, "Falha ao gravar a origem do lead {Telefone}", msgMeta.From);
                                }
                            }

                            // Dispara pros webhooks configurados pelo tenant. Mesmo isolamento em
                            // try/catch do bloco de status acima -- nao pode derrubar o salvamento
                            // da mensagem, que e o efeito principal deste webhook.
                            try
                            {
                                await _webhookDispatcherService.Disparar("mensagem_recebida", new MensagemRecebidaBroadcastDto
                                {
                                    EmpresaId = novaMensagem.EmpresaId,
                                    ContatoId = novaMensagem.ContatoId,
                                    TelefoneRemetente = novaMensagem.TelefoneRemetente,
                                    Conteudo = novaMensagem.Conteudo,
                                    DataRecebimento = novaMensagem.DataRecebimento,
                                    MidiaId = novaMensagem.MidiaId,
                                    TipoMidia = novaMensagem.TipoMidia
                                }, empresaId);
                            }
                            catch (Exception exWebhook)
                            {
                                _logger.LogError(exWebhook, "Falha ao disparar webhooks configurados para mensagem_recebida de {Telefone}", msgMeta.From);
                            }

                            // Dispara o Flow so pra contato ja cadastrado (sem isso nao ha
                            // ConversationState.ContatoId pra gravar) e so pra texto livre --
                            // e o unico tipo de gatilho/resposta que o orquestrador hoje casa.
                            // Isolado num try/catch proprio: uma falha no Flow (banco, Meta,
                            // JSON de variaveis malformado) nao pode derrubar o salvamento da
                            // mensagem recebida, que e o efeito principal deste webhook.
                            // Inclui resposta de botao e de lista: pro flow, o texto do botao que
                            // o cliente tocou vale como resposta dele igual a texto digitado.
                            var tipoQueAlimentaFlow = msgMeta.Type == "text" || msgMeta.Type == "button" || msgMeta.Type == "interactive";

                            if (contato != null && tipoQueAlimentaFlow && !string.IsNullOrWhiteSpace(novaMensagem.Conteudo))
                            {
                                try
                                {
                                    // O referral (e com ele o id do anuncio) so vem na PRIMEIRA
                                    // mensagem de quem chega por Click-to-WhatsApp -- que e
                                    // exatamente quando o flow precisa dele pra escolher certo.
                                    // Numero cadastrado por outra empresa nao seleciona flow desta:
                                    // sem ele, valem os flows genericos da empresa da mensagem.
                                    var numeroDoFlow = empresaId == empresaDoNumero ? numeroOrigem?.Id : null;

                                    await _flowOrchestratorService.ProcessarMensagem(
                                        empresaId, contato.Id, msgMeta.From, novaMensagem.Conteudo,
                                        metadata.PhoneNumberId, numeroDoFlow, msgMeta.Referral?.SourceId);
                                }
                                catch (Exception exFlow)
                                {
                                    _logger.LogError(exFlow, "Falha ao processar Flow para mensagem recebida de {Telefone}", msgMeta.From);
                                }
                            }
                        }
                    }
                }

                // Salva todas as mensagens mapeadas
                if (mensagensParaSalvar.Any())
                {
                    foreach (var mensagem in mensagensParaSalvar)
                    {
                        await _unitOfWork.MensagemRecebida.Incluir(mensagem);
                    }
                }

                response.AddValue(new RecebeMensagemWebhookResult
                {
                    Sucesso = true,
                    Mensagem = mensagensParaSalvar.FirstOrDefault()?.Conteudo ?? "Evento processado sem novas mensagens.",
                    MensagensSalvas = mensagensParaSalvar.Select(m => new MensagemRecebidaBroadcastDto
                    {
                        EmpresaId = m.EmpresaId,
                        ContatoId = m.ContatoId,
                        TelefoneRemetente = m.TelefoneRemetente,
                        Conteudo = m.Conteudo,
                        DataRecebimento = m.DataRecebimento,
                        MidiaId = m.MidiaId,
                        TipoMidia = m.TipoMidia
                    }).ToList(),
                    StatusAtualizados = statusAtualizados
                });
            }
            catch (Exception ex) 
            {
                response.AddErroServico(ex, _logger, nameof(RecebeMensagemWebhookHandler));
            }

            return response;
        }

        private async Task<bool> JaProcessadaAsync(List<Guid> empresas, string wamid)
        {
            foreach (var empresa in empresas)
            {
                if (await _unitOfWork.MensagemRecebida.ExistePorWamid(empresa, wamid)) return true;
            }
            return false;
        }

        // Com numero compartilhado a Meta nao diz com qual empresa o cliente esta falando. Do sinal
        // mais forte para o mais fraco: a mensagem que ele respondeu, quem mandou o ultimo template
        // para ele, quem tem o telefone dele cadastrado. Sem nenhum, e lead novo: fica com a dona.
        private async Task<Guid> ResolverEmpresaDaMensagemAsync(List<Guid> empresas, WebhookMessageCommand mensagem)
        {
            var dona = empresas[0];
            if (empresas.Count == 1) return dona;

            if (!string.IsNullOrEmpty(mensagem.Context?.Id))
            {
                var respondida = await _unitOfWork.HistoricoDisparo.ObterPorWamidMeta(mensagem.Context.Id);
                if (respondida != null && empresas.Contains(respondida.EmpresaId)) return respondida.EmpresaId;
            }

            var telefones = Helpers.TelefoneHelper.VariantesParaBusca(mensagem.From!);

            var doUltimoTemplate = await _unitOfWork.HistoricoDisparo.ObterEmpresaDoUltimoTemplate(empresas, telefones);
            if (doUltimoTemplate.HasValue) return doUltimoTemplate.Value;

            var comContato = (await _unitOfWork.Contato.ObterEmpresasComTelefone(empresas, telefones)).ToList();
            if (comContato.Count > 0 && !comContato.Contains(dona)) return comContato[0];

            return dona;
        }

        // O Contato pertence a um usuario, nao a empresa direto: usa o primeiro admin dela, que e
        // quem "recebe" o lead. Falha aqui nao derruba o webhook -- a mensagem ja foi salva.
        private static string TextoOu(string? texto, string padrao) =>
            string.IsNullOrWhiteSpace(texto) ? padrao : texto.Trim();

        // Contato importado sem nome (ou criado aqui antes, so com o telefone) aparecia no chat como
        // "Contato 5511...". Quando ele responde, o nome do perfil do WhatsApp ocupa a vaga; nome
        // cadastrado nunca e sobrescrito. Falha aqui nao pode atrapalhar o recebimento da mensagem.
        private async Task PreencherNomeDoPerfilAsync(Entidades.Contato contato, string? nomePerfil)
        {
            if (string.IsNullOrWhiteSpace(nomePerfil)) return;
            if (!string.IsNullOrWhiteSpace(contato.NomeContato) && contato.NomeContato != contato.Telefone) return;

            try
            {
                if (await _unitOfWork.Contato.PreencherNomeSeVazio(contato.Id, nomePerfil.Trim()) > 0)
                    contato.NomeContato = nomePerfil.Trim();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao gravar o nome do perfil no contato {ContatoId}", contato.Id);
            }
        }

        private async Task<Entidades.Contato?> CriarContatoDoRemetenteAsync(Guid empresaId, string telefone, string? nomePerfil)
        {
            try
            {
                var usuarios = await _unitOfWork.Usuario.ObterPorEmpresa(empresaId);
                var dono = usuarios.FirstOrDefault(u => u.IsAdmin == true) ?? usuarios.FirstOrDefault();

                if (dono == null)
                {
                    _logger.LogWarning("Empresa {EmpresaId} sem usuario: contato de {Telefone} nao criado", empresaId, telefone);
                    return null;
                }

                var novoContato = new Entidades.Contato
                {
                    Id = Guid.NewGuid(),
                    UsuarioId = dono.Id,
                    EmpresaId = empresaId,
                    Telefone = telefone,
                    NomeContato = string.IsNullOrWhiteSpace(nomePerfil) ? telefone : nomePerfil,
                    DataCriacao = DateTime.Now
                };

                await _unitOfWork.Contato.Incluir(novoContato);
                _logger.LogInformation("Contato criado automaticamente para {Telefone} ({Nome})", telefone, novoContato.NomeContato);

                return novoContato;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Falha ao criar contato automatico para {Telefone}", telefone);
                return null;
            }
        }
    }
}
