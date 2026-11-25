using Newtonsoft.Json.Linq;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Enums;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjetoMetaMensagem.Dominio.Helpers.MensagemFormatter
{
    // Partes do template alem do corpo (que ja fica pronto em HistoricoDisparo.Conteudo), para o
    // chat mostrar a mensagem como o cliente recebeu: cabecalho com a midia, rodape e botoes.
    public class TemplateChatDto
    {
        // NONE, TEXT, IMAGE, VIDEO ou DOCUMENT.
        public string TipoCabecalho { get; set; } = "NONE";
        public string? TextoCabecalho { get; set; }
        // Link da midia que foi no envio (QR do Pix, logo...). Nulo quando o payload nao foi gravado.
        public string? UrlMidiaCabecalho { get; set; }
        public string? Rodape { get; set; }
        public List<BotaoChatDto> Botoes { get; set; } = new();
    }

    public class BotaoChatDto
    {
        // QUICK_REPLY, URL, PHONE_NUMBER ou COPY_CODE.
        public string Tipo { get; set; } = "QUICK_REPLY";
        public string Texto { get; set; } = string.Empty;
        // Url com a parte variavel ja trocada pelo valor enviado (ex: pagina do Pix do cliente).
        public string? Url { get; set; }
        public string? Telefone { get; set; }
    }

    public static class TemplateNoChat
    {
        // payloadEnvio = JSON exato enviado a Meta (HistoricoDisparo.PayloadEnvio). E de la que saem
        // o link da midia do cabecalho e o valor da parte variavel do botao. Sem ele, o botao
        // dinamico aparece sem link em vez de com um link quebrado.
        public static TemplateChatDto? Montar(Template? template, string? payloadEnvio)
        {
            if (template == null) return null;

            List<TemplateComponenteDto> componentes;
            try { componentes = template.Componentes; }
            catch { return null; }

            var payload = LerComponentesDoPayload(payloadEnvio);
            var dto = new TemplateChatDto();

            var cabecalho = componentes.FirstOrDefault(c => c.Tipo == TipoComponenteTemplate.Header);
            if (cabecalho != null)
            {
                dto.TipoCabecalho = cabecalho.FormatMidia switch
                {
                    TipoMidiaTemplate.Text => "TEXT",
                    TipoMidiaTemplate.Image => "IMAGE",
                    TipoMidiaTemplate.Video => "VIDEO",
                    TipoMidiaTemplate.Document => "DOCUMENT",
                    _ => "NONE"
                };
                dto.TextoCabecalho = cabecalho.FormatMidia == TipoMidiaTemplate.Text ? cabecalho.Texto : null;
                dto.UrlMidiaCabecalho = LinkDaMidia(payload);
            }

            dto.Rodape = componentes.FirstOrDefault(c => c.Tipo == TipoComponenteTemplate.Footer)?.Texto;

            var botoes = componentes.FirstOrDefault(c => c.Tipo == TipoComponenteTemplate.Buttons)?.Botoes ?? new();
            for (var i = 0; i < botoes.Count; i++)
            {
                var b = botoes[i];
                dto.Botoes.Add(b.Tipo switch
                {
                    TipoBotaoTemplate.Url => new BotaoChatDto { Tipo = "URL", Texto = b.Texto, Url = UrlDoBotao(b.Url, payload, i) },
                    TipoBotaoTemplate.PhoneNumber => new BotaoChatDto { Tipo = "PHONE_NUMBER", Texto = b.Texto, Telefone = b.NumeroTelefone },
                    TipoBotaoTemplate.CopyCode => new BotaoChatDto { Tipo = "COPY_CODE", Texto = "Copiar código" },
                    _ => new BotaoChatDto { Tipo = "QUICK_REPLY", Texto = b.Texto }
                });
            }

            return dto;
        }

        private static List<JObject> LerComponentesDoPayload(string? payloadEnvio)
        {
            if (string.IsNullOrWhiteSpace(payloadEnvio)) return new();
            try
            {
                var raiz = JObject.Parse(payloadEnvio);
                // Lote grava so o "template"; envio individual pode gravar o request inteiro.
                var componentes = raiz["components"] ?? raiz["template"]?["components"];
                return componentes is JArray lista ? lista.OfType<JObject>().ToList() : new();
            }
            catch
            {
                return new();
            }
        }

        private static string? LinkDaMidia(List<JObject> payload)
        {
            var parametro = payload
                .Where(c => string.Equals(c["type"]?.ToString(), "header", StringComparison.OrdinalIgnoreCase))
                .SelectMany(c => c["parameters"] as JArray ?? new JArray())
                .OfType<JObject>()
                .FirstOrDefault();

            return parametro == null
                ? null
                : (parametro["image"] ?? parametro["video"] ?? parametro["document"])?["link"]?.ToString();
        }

        private static string? UrlDoBotao(string? urlDoTemplate, List<JObject> payload, int indice)
        {
            if (string.IsNullOrWhiteSpace(urlDoTemplate)) return null;
            if (!urlDoTemplate.Contains("{{")) return urlDoTemplate;

            var valor = payload
                .Where(c => string.Equals(c["type"]?.ToString(), "button", StringComparison.OrdinalIgnoreCase)
                            && c["index"]?.ToString() == indice.ToString())
                .SelectMany(c => c["parameters"] as JArray ?? new JArray())
                .OfType<JObject>()
                .Select(p => p["text"]?.ToString())
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));

            return valor == null ? null : urlDoTemplate.Replace("{{1}}", valor);
        }
    }
}
