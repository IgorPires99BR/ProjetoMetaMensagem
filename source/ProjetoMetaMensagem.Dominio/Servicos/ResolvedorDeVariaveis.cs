using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.UseCases.Messages.EnviarMensagemTemplateMetaLote;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ProjetoMetaMensagem.Dominio.Servicos
{
    // Unica fonte de verdade de "de onde sai o valor de cada variavel do template", usada pelo
    // disparo em lote (tela de Disparos) e pelo processamento de Agendamentos -- antes cada um
    // tinha a sua copia da regra, e um campo novo (valorFatura) so existia num dos lados.
    public static class ResolvedorDeVariaveis
    {
        public const string Fixo = "fixo";
        public const string ParametroCadastrado = "parametro";
        // Nome do mes do envio (ex: "Outubro"), igual pra todos os destinatarios. Resolvido na
        // hora do envio, entao num agendamento recorrente acompanha o mes de cada execucao.
        public const string MesAtual = "mesAtual";

        // Campos do Contato que uma variavel (ou um Parametro CAMPO_CONTATO) pode puxar.
        public const string Nome = "nome";
        public const string NomeCliente = "nomeCliente";
        public const string Telefone = "telefone";
        public const string ValorFatura = "valorFatura";
        public const string DiaVencimento = "diaVencimento";
        // Data completa do vencimento no mes de referencia (ex: dia 20 em setembro -> 20/09/2026).
        public const string DataVencimento = "dataVencimento";
        // Mesmo dia, um mes antes (ex: envio em outubro -> 20/09/2026): pra cobrar fatura em atraso.
        public const string DataVencimentoMesAnterior = "dataVencimentoMesAnterior";
        public const string TaxaJuros = "taxaJuros";
        public const string TaxaJurosMensal = "taxaJurosMensal";
        // Fatura + multa + juros do dia (CalculoCobrancaPix) -- o mesmo valor do Pix gerado.
        public const string ValorAtualizado = "valorAtualizado";
        // Mesmo calculo, com o vencimento do mes passado. Se o contato tem cobranca em aberto
        // vencendo no mes passado, o valor e o dela (bate com o link); senao, o do cadastro.
        public const string ValorAtualizadoMesAnterior = "valorAtualizadoMesAnterior";
        // Dependem do Pix gerado no Asaas, que so existe no momento do envio: aqui viram
        // marcadores, trocados pelo PreparadorCobrancaPix depois que o Pix e criado.
        public const string PixCopiaECola = "pixCopiaECola";
        public const string LinkPagamento = "linkPagamento";
        // Link da cobranca que o contato ja tem em aberto (vencimento no mes atual ou no passado),
        // para lembrar o cliente sem abrir outra: o template nao precisa "gerar cobranca".
        public const string LinkCobrancaMesAtual = "linkCobrancaMesAtual";
        public const string LinkCobrancaMesAnterior = "linkCobrancaMesAnterior";

        public const string MarcadorPixCopiaECola = "\u0001PIX_COPIA_E_COLA\u0001";
        public const string MarcadorLinkPagamento = "\u0001PIX_LINK_PAGAMENTO\u0001";
        // Trocados por PreparadorCobrancaPix.AplicarCobrancasEmAbertoAsync, que busca a cobranca.
        public const string MarcadorLinkCobrancaMesAtual = "\u0001LINK_COBRANCA_MES_ATUAL\u0001";
        public const string MarcadorLinkCobrancaMesAnterior = "\u0001LINK_COBRANCA_MES_ANTERIOR\u0001";
        public const string MarcadorValorMesAnterior = "\u0001VALOR_MES_ANTERIOR\u0001";

        // Botao de URL (pagina do Pix) com a cobranca em aberto mais recente de cada contato, de
        // qualquer mes. A tela pede com OrigemBotao; o lote guarda o marcador no lugar do sufixo.
        public const string BotaoUltimaCobrancaEmAberto = "ultimaCobrancaEmAberto";
        public const string MarcadorBotaoUltimaCobrancaEmAberto = "\u0001BOTAO_ULTIMA_COBRANCA_EM_ABERTO\u0001";

        public static bool EhMarcadorDeCobrancaEmAberto(string? valor) =>
            valor == MarcadorLinkCobrancaMesAtual || valor == MarcadorLinkCobrancaMesAnterior || valor == MarcadorValorMesAnterior;

        public static readonly string[] CamposDoContato =
        {
            Nome, NomeCliente, Telefone, ValorFatura, DiaVencimento, DataVencimento, DataVencimentoMesAnterior, TaxaJuros, TaxaJurosMensal,
            ValorAtualizado, ValorAtualizadoMesAnterior, PixCopiaECola, LinkPagamento, LinkCobrancaMesAtual, LinkCobrancaMesAnterior
        };

        // Sem casa decimal fixa em pt-BR (405 vira "405,00") o template sai com o valor cru do
        // banco (405.00, com ponto) -- errado pro publico brasileiro.
        private static readonly CultureInfo Brasil = new("pt-BR");

        public static bool OrigemValida(string? origem) =>
            origem == Fixo || origem == ParametroCadastrado || origem == MesAtual || CamposDoContato.Contains(origem);

        // Diz se o valor muda de contato pra contato: so o texto fixo (direto ou via parametro
        // FIXO) vale igual pra todo mundo.
        public static bool DependeDoContato(AgendamentoVariavelDto variavel, IReadOnlyDictionary<Guid, Parametro> parametros)
        {
            if (variavel.Origem == Fixo || variavel.Origem == MesAtual) return false;

            if (variavel.Origem == ParametroCadastrado)
            {
                return variavel.ParametroId.HasValue
                    && parametros.TryGetValue(variavel.ParametroId.Value, out var parametro)
                    && parametro.Tipo == Parametro.CampoDoContato;
            }

            return true;
        }

        public static string Resolver(
            AgendamentoVariavelDto variavel, Contato? contato,
            IReadOnlyDictionary<Guid, Parametro> parametros, DateTime hoje)
        {
            if (variavel.Origem == Fixo)
                return (variavel.ValorFixo ?? string.Empty).Trim();

            if (variavel.Origem == MesAtual)
                return NomeDoMes(hoje);

            if (variavel.Origem == ParametroCadastrado)
            {
                if (!variavel.ParametroId.HasValue || !parametros.TryGetValue(variavel.ParametroId.Value, out var parametro))
                    return string.Empty;

                return parametro.Tipo == Parametro.CampoDoContato
                    ? ResolverCampo(parametro.Valor, contato, hoje)
                    : (parametro.Valor ?? string.Empty).Trim();
            }

            return ResolverCampo(variavel.Origem, contato, hoje);
        }

        // Mensagem sobre uma cobranca que ja existe: valor e vencimento sao os DELA, nao os do
        // cadastro atual. Pelo contato, a recorrencia de uma fatura de outubro enviada em novembro
        // sairia com vencimento em novembro e o valor nao bateria com o do Pix.
        public static string ResolverDaCobranca(
            AgendamentoVariavelDto variavel, Contato contato, CobrancaCliente cobranca,
            IReadOnlyDictionary<Guid, Parametro> parametros, DateTime hoje)
        {
            var campo = variavel.Origem;
            if (campo == ParametroCadastrado && variavel.ParametroId.HasValue
                && parametros.TryGetValue(variavel.ParametroId.Value, out var parametro)
                && parametro.Tipo == Parametro.CampoDoContato)
            {
                campo = parametro.Valor;
            }

            return campo switch
            {
                ValorFatura => $"R$ {cobranca.Valor.ToString("N2", Brasil)}",
                // A cobranca da recorrencia e a referencia: "mes passado" e "mes atual" falam dela.
                ValorAtualizado or ValorAtualizadoMesAnterior => FormatarValor(cobranca.ValorCobrado ?? cobranca.Valor),
                LinkCobrancaMesAtual or LinkCobrancaMesAnterior => MarcadorLinkPagamento,
                DiaVencimento => cobranca.DataVencimento.Day.ToString(),
                DataVencimento => cobranca.DataVencimento.ToString("dd/MM/yyyy", Brasil),
                _ => Resolver(variavel, contato, parametros, hoje)
            };
        }

        private static string ResolverCampo(string? campo, Contato? contato, DateTime hoje)
        {
            if (contato == null) return string.Empty;

            return campo switch
            {
                Nome => contato.NomeContato ?? string.Empty,
                NomeCliente => contato.NomeCliente ?? string.Empty,
                Telefone => contato.Telefone ?? string.Empty,
                // "R$ " montado a mao em vez do formato "C": no pt-BR o "C" separa o simbolo com
                // espaco nao separavel (U+00A0), e a mensagem deve sair com espaco comum.
                ValorFatura => contato.ValorFatura.HasValue ? $"R$ {contato.ValorFatura.Value.ToString("N2", Brasil)}" : string.Empty,
                DiaVencimento => contato.DiaVencimento?.ToString() ?? string.Empty,
                DataVencimento => DataDeVencimento(contato.DiaVencimento, hoje),
                // AddMonths cuida da virada de ano (janeiro -> dezembro anterior); o dia 31 cai no
                // ultimo dia do mes anterior pelo mesmo clamp do DataVencimento.
                DataVencimentoMesAnterior => DataDeVencimento(contato.DiaVencimento, hoje.AddMonths(-1)),
                TaxaJuros => contato.TaxaJuros?.ToString("N2", Brasil) ?? string.Empty,
                TaxaJurosMensal => contato.TaxaJurosMensal?.ToString("N2", Brasil) ?? string.Empty,
                ValorAtualizado => FormatarValorAtualizado(contato, hoje),
                ValorAtualizadoMesAnterior => MarcadorValorMesAnterior,
                PixCopiaECola => MarcadorPixCopiaECola,
                LinkPagamento => MarcadorLinkPagamento,
                LinkCobrancaMesAtual => MarcadorLinkCobrancaMesAtual,
                LinkCobrancaMesAnterior => MarcadorLinkCobrancaMesAnterior,
                _ => string.Empty
            };
        }

        // Dia de vencimento do contato aplicado ao mes/ano de "hoje". Clampado pro ultimo dia do
        // mes quando o vencimento (ex: 31) nao existe no mes corrente -- mesmo criterio da
        // recorrencia Mensal e do VenceHoje do ProcessaAgendamentoHandler.
        //
        // Extraido em CalcularDataVencimento (devolve DateTime) porque o CobrancaClienteFactory
        // tambem precisa desse clamp pra gravar CobrancaCliente.DataVencimento -- duplicar essa
        // conta foi exatamente o tipo de bug que este arquivo existe pra evitar (ver comentario
        // da classe).
        private static string FormatarValorAtualizado(Contato contato, DateTime hoje) =>
            FormatarValorAtualizado(contato, CalcularDataVencimento(contato.DiaVencimento, hoje) ?? hoje.Date, hoje);

        // Sem cobranca em aberto do mes passado: fatura do cadastro com os encargos desde o
        // vencimento do mes passado.
        public static string FormatarValorAtualizadoMesAnterior(Contato contato, DateTime hoje) =>
            FormatarValorAtualizado(contato, CalcularDataVencimento(contato.DiaVencimento, hoje.AddMonths(-1)) ?? hoje.Date, hoje);

        private static string FormatarValorAtualizado(Contato contato, DateTime vencimento, DateTime hoje)
        {
            if (!contato.ValorFatura.HasValue) return string.Empty;

            var valor = CalculoCobrancaPix.ValorAtualizado(contato.ValorFatura.Value, contato.TaxaJuros, contato.TaxaJurosMensal, vencimento, hoje);
            return FormatarValor(valor);
        }

        // "R$ " montado a mao: ver o comentario do ValorFatura em ResolverCampo.
        public static string FormatarValor(decimal valor) => $"R$ {valor.ToString("N2", Brasil)}";

        // O pt-BR devolve o mes em minusculo ("outubro"); capitalizado porque costuma abrir frase
        // ou vir depois de ":" no template.
        public static string NomeDoMes(DateTime hoje)
        {
            var mes = Brasil.DateTimeFormat.GetMonthName(hoje.Month);
            return char.ToUpper(mes[0], Brasil) + mes.Substring(1);
        }

        public static string DataDeVencimento(int? diaVencimento, DateTime hoje) =>
            CalcularDataVencimento(diaVencimento, hoje)?.ToString("dd/MM/yyyy", Brasil) ?? string.Empty;

        public static DateTime? CalcularDataVencimento(int? diaVencimento, DateTime hoje)
        {
            if (!diaVencimento.HasValue) return null;

            var dia = Math.Min(diaVencimento.Value, DateTime.DaysInMonth(hoje.Year, hoje.Month));
            return new DateTime(hoje.Year, hoje.Month, dia);
        }

        // Preenche ParametrosBody (valores iguais pra todos) e ParametrosBodyPorContato (valores
        // de cada destinatario) do comando a partir das definicoes de variavel. Mesmo formato
        // que a tela de Disparos ja montava a mao: o slot "global" de uma variavel que depende do
        // contato fica vazio de proposito, o valor real vai por telefone.
        public static void Preencher(
            EnviarMensagemTemplateMetaLoteCommand comando,
            IReadOnlyList<AgendamentoVariavelDto> variaveis,
            IEnumerable<(string Telefone, Contato Contato)> destinatarios,
            IReadOnlyDictionary<Guid, Parametro> parametros,
            DateTime hoje)
        {
            if (variaveis == null || variaveis.Count == 0) return;

            comando.ParametrosBody = variaveis
                .Select(v => DependeDoContato(v, parametros) ? string.Empty : Resolver(v, null, parametros, hoje))
                .ToList();

            if (!variaveis.Any(v => DependeDoContato(v, parametros))) return;

            // Por contato, nao por telefone: contatos diferentes podem dividir o mesmo numero e
            // cada um precisa dos proprios valores (fatura, vencimento...). O mapa por telefone
            // que o front antigo mandava e descartado pra nao vencer o do contato.
            comando.ParametrosBodyPorTelefone = new Dictionary<string, List<string>>();
            comando.ParametrosBodyPorContato = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, contato) in destinatarios)
            {
                comando.ParametrosBodyPorContato[contato.Id.ToString()] = variaveis
                    .Select(v => Resolver(v, contato, parametros, hoje))
                    .ToList();
            }
        }
    }
}
