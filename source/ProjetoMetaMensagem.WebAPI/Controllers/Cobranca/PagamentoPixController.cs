using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Servicos;
using QRCoder;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace ProjetoMetaMensagem.WebAPI.Controllers.Cobranca
{
    // Pagina publica do Pix de uma cobranca: destino do botao "Pagar com Pix" do template e
    // origem da imagem do QR no cabecalho. Quem abre e o cliente final, sem login.
    //
    // O txid (Id da cobranca, 122 bits aleatorios) e a unica chave -- nao da pra adivinhar o de
    // outra pessoa. A pagina so mostra o que ja foi enviado ao proprio cliente no WhatsApp.
    [AllowAnonymous]
    public class PagamentoPixController : ControllerBase
    {
        private static readonly Regex FormatoTxid = new("^[a-f0-9]{32}$", RegexOptions.Compiled);
        private static readonly CultureInfo Brasil = new("pt-BR");

        private readonly IUnitOfWork _unitOfWork;

        public PagamentoPixController(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        [HttpGet("pix/{txid}/qrcode.png")]
        public async Task<IActionResult> QrCode([FromRoute] string txid)
        {
            var cobranca = await ObterCobranca(txid);
            if (cobranca?.PixCopiaECola == null) return NotFound();

            using var gerador = new QRCodeGenerator();
            using var dados = gerador.CreateQrCode(cobranca.PixCopiaECola, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(dados).GetGraphic(12);

            // A Meta baixa a imagem uma vez por mensagem; cache curto evita reprocessar o QR a
            // cada abertura da pagina sem prender um QR antigo se a cobranca mudar.
            Response.Headers.CacheControl = "public, max-age=600";
            return File(png, "image/png");
        }

        [HttpGet("pix/{txid}")]
        public async Task<IActionResult> Pagina([FromRoute] string txid)
        {
            var cobranca = await ObterCobranca(txid);
            if (cobranca?.PixCopiaECola == null)
                return Content(Montar("Cobrança não encontrada", "<p class=\"aviso\">Este link de pagamento não existe ou foi removido.</p>"), "text/html; charset=utf-8");

            var empresa = await _unitOfWork.Empresa.ObterPorId(cobranca.EmpresaId);
            var nomeEmpresa = WebUtility.HtmlEncode(empresa?.Nome ?? "");
            var valor = (cobranca.ValorCobrado ?? cobranca.Valor).ToString("N2", Brasil);
            var vencimento = cobranca.DataVencimento.ToString("dd/MM/yyyy", Brasil);
            // Nome como esta na aba Contatos: o titular da fatura (NomeCliente) e, sem ele, quem
            // atende o WhatsApp (NomeContato).
            var contato = await _unitOfWork.Contato.ObterPorId(cobranca.ContatoId, cobranca.EmpresaId);
            var nomeCliente = WebUtility.HtmlEncode(NomeDoCliente(contato));
            var linhaEmpresa = (nomeEmpresa == "" ? "" : $@"<p class=""linha""><span>Cobrança de</span><strong>{nomeEmpresa}</strong></p>")
                + (nomeCliente == "" ? "" : $@"<p class=""linha""><span>Cliente</span><strong>{nomeCliente}</strong></p>");

            string corpo;
            if (cobranca.Status == StatusCobrancaCliente.Paga)
            {
                var pagoEm = cobranca.DataPagamento?.ToString("dd/MM/yyyy 'às' HH:mm", Brasil) ?? "";
                corpo = $@"<p class=""ok"">Pagamento confirmado{(pagoEm == "" ? "" : " em " + pagoEm)}.</p>
{linhaEmpresa}
<p class=""linha""><span>Valor</span><strong>R$ {valor}</strong></p>";
            }
            else if (StatusCobrancaCliente.EmAberto(cobranca.Status) && cobranca.Ativo
                     && cobranca.PixExpiraEm.HasValue && cobranca.PixExpiraEm.Value < HorarioBrasilia.Agora()
                     && cobranca.PixExpiraEm.Value > HorarioBrasilia.Agora().AddHours(-2))
            {
                // Vencida continua pagavel: a consulta periodica troca este Pix por um com os juros
                // do dia, no mesmo link, minutos depois da validade (BaixaCobrancaPix). Passadas 2h
                // sem troca (contato inativado, Pix desligado na empresa), cai no aviso abaixo.
                corpo = @"<p class=""aviso"">Estamos atualizando o valor desta cobrança com os juros do dia. Tente novamente em alguns minutos.</p>";
            }
            else if (!StatusCobrancaCliente.EmAberto(cobranca.Status) || (cobranca.PixExpiraEm.HasValue && cobranca.PixExpiraEm.Value < HorarioBrasilia.Agora()))
            {
                corpo = $@"<p class=""aviso"">Este Pix não está mais disponível para pagamento. Fale com {(nomeEmpresa == "" ? "quem enviou a cobrança" : nomeEmpresa)} para receber um novo.</p>";
            }
            else
            {
                var encargos = (cobranca.Multa ?? 0m) + (cobranca.Juros ?? 0m);
                var copiaECola = WebUtility.HtmlEncode(cobranca.PixCopiaECola);
                var validoAte = cobranca.PixExpiraEm?.ToString("dd/MM/yyyy 'às' HH:mm", Brasil);
                corpo = $@"{linhaEmpresa}
<p class=""linha""><span>Valor</span><strong>R$ {valor}</strong></p>
<p class=""linha""><span>Vencimento</span><strong>{vencimento}</strong></p>
{(encargos > 0 ? $@"<p class=""nota"">Inclui R$ {encargos.ToString("N2", Brasil)} de multa e juros por atraso.</p>" : "")}
{NotaDeQuemRecebe(cobranca.RecebidaNaPlataforma, nomeEmpresa)}
<img class=""qr"" src=""/pix/{cobranca.Txid}/qrcode.png"" alt=""QR Code do Pix"" width=""240"" height=""240"">
<p class=""nota"">Abra o app do seu banco, escolha Pix &gt; Pix Copia e Cola e cole o código abaixo.</p>
<textarea id=""codigo"" readonly rows=""4"">{copiaECola}</textarea>
<button id=""copiar"" type=""button"">Copiar código Pix</button>
{(LinkExternoSeguro(cobranca.LinkPagamentoExterno) is { } linkExterno ? $@"<a class=""externo"" href=""{WebUtility.HtmlEncode(linkExterno)}"" target=""_blank"" rel=""noopener"">Abrir no Mercado Pago</a>" : "")}
{(validoAte == null ? "" : $@"<p class=""nota"">Válido até {validoAte}.</p>")}
<script>
document.getElementById('copiar').addEventListener('click', function () {{
  var campo = document.getElementById('codigo'), botao = this;
  function feito() {{ botao.textContent = 'Código copiado'; setTimeout(function () {{ botao.textContent = 'Copiar código Pix'; }}, 2500); }}
  if (navigator.clipboard) {{ navigator.clipboard.writeText(campo.value).then(feito); }}
  else {{ campo.select(); document.execCommand('copy'); feito(); }}
}});
</script>";
            }

            var titulo = nomeEmpresa == "" ? "Pagamento via Pix" : $"Pagamento via Pix · {nomeEmpresa}";
            Response.Headers.CacheControl = "no-store";
            return Content(Montar(titulo, corpo), "text/html; charset=utf-8");
        }

        public static string NomeDoCliente(Dominio.Entidades.Contato? contato) =>
            !string.IsNullOrWhiteSpace(contato?.NomeCliente) ? contato.NomeCliente.Trim()
            : !string.IsNullOrWhiteSpace(contato?.NomeContato) ? contato.NomeContato.Trim()
            : "";

        // Na conta da plataforma o app do banco mostra outro recebedor, nao a empresa que o cliente
        // conhece: sem este aviso, o Pix parece golpe.
        public static string NotaDeQuemRecebe(bool recebidaNaPlataforma, string nomeEmpresa) =>
            !recebidaNaPlataforma || nomeEmpresa == "" || nomeEmpresa.Equals("Contact Solution", StringComparison.OrdinalIgnoreCase)
                ? ""
                : $@"<p class=""nota"">O pagamento é recebido pela Contact Solution, responsável pela cobrança de {nomeEmpresa}.</p>";

        // O ticket_url vem da resposta do provedor, mas vira link numa pagina publica: so https do
        // proprio Mercado Pago.
        private static string? LinkExternoSeguro(string? link) =>
            Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.EndsWith(".mercadopago.com.br") || uri.Host.EndsWith(".mercadopago.com") || uri.Host == "mercadopago.com.br")
                ? uri.ToString()
                : null;

        private async Task<Dominio.Entidades.CobrancaCliente?> ObterCobranca(string txid)
        {
            txid = (txid ?? "").ToLowerInvariant();
            if (!FormatoTxid.IsMatch(txid)) return null;
            return await _unitOfWork.CobrancaCliente.ObterPorTxid(txid);
        }

        private static string Montar(string titulo, string corpo) => $@"<!doctype html>
<html lang=""pt-BR"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<meta name=""robots"" content=""noindex"">
<title>{titulo}</title>
<style>
  :root {{ --bg:#f4f6fb; --card:#fff; --texto:#1c2333; --suave:#5d6577; --borda:#e1e5ee; --azul:#2f5fe0; --verde:#1e9e57; --alerta:#b4541a; }}
  @media (prefers-color-scheme: dark) {{ :root {{ --bg:#11151d; --card:#1a202b; --texto:#e8ebf2; --suave:#a3aabb; --borda:#2c3442; --azul:#6f93ff; --verde:#46c983; --alerta:#f0a060; }} }}
  * {{ box-sizing:border-box; }}
  body {{ margin:0; background:var(--bg); color:var(--texto); font:16px/1.5 system-ui,-apple-system,'Segoe UI',Roboto,sans-serif; }}
  main {{ max-width:420px; margin:0 auto; padding:24px 16px 40px; }}
  .card {{ background:var(--card); border:1px solid var(--borda); border-radius:14px; padding:22px 18px; }}
  h1 {{ font-size:1.15rem; margin:0 0 16px; }}
  .linha {{ display:flex; justify-content:space-between; margin:6px 0; }}
  .linha span {{ color:var(--suave); }}
  .nota {{ color:var(--suave); font-size:.86rem; margin:10px 0; }}
  .qr {{ display:block; width:240px; max-width:100%; height:auto; margin:16px auto; background:#fff; padding:8px; border-radius:8px; }}
  textarea {{ width:100%; font:13px/1.4 ui-monospace,Menlo,Consolas,monospace; padding:10px; border:1px solid var(--borda); border-radius:8px; background:var(--bg); color:var(--texto); resize:none; word-break:break-all; }}
  button {{ width:100%; margin-top:10px; padding:13px; border:0; border-radius:10px; background:var(--azul); color:#fff; font-size:1rem; font-weight:600; cursor:pointer; }}
  .externo {{ display:block; margin-top:10px; padding:12px; border:1px solid var(--azul); border-radius:10px; color:var(--azul); text-align:center; font-weight:600; text-decoration:none; }}
  .ok {{ color:var(--verde); font-weight:600; }}
  .aviso {{ color:var(--alerta); }}
</style>
</head>
<body><main><div class=""card""><h1>{titulo}</h1>{corpo}</div></main></body>
</html>";
    }
}
