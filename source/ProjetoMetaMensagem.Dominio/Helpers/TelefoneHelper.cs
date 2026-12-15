using System.Text.RegularExpressions;

namespace ProjetoMetaMensagem.Dominio.Helpers
{
    public static class TelefoneHelper
    {
        // DDD antes do 55 (1155 9XXXX-XXXX): cadastro digitado com o codigo do pais no lugar errado.
        private static readonly Regex DdiInvertido = new(@"^([1-9][1-9])55(9\d{8}|[2-9]\d{7})$", RegexOptions.Compiled);

        // Devolve o telefone como veio quando nao ha inversao.
        public static string CorrigirDdiInvertido(string telefone)
        {
            var digitos = SoDigitos(telefone);
            var partes = DdiInvertido.Match(digitos);
            // Comecando com 55 ja esta na ordem certa (o DDD 55 tambem existe).
            return partes.Success && !digitos.StartsWith("55")
                ? $"55{partes.Groups[1].Value}{partes.Groups[2].Value}"
                : telefone;
        }

        // Com ou sem o 55, com ou sem o 9, com o 55 invertido: tudo cai no mesmo WhatsApp, e
        // comparar so o texto mandava a mesma mensagem duas vezes para a pessoa.
        public static bool MesmoNumero(string? a, string? b) =>
            VariantesParaBusca(a ?? string.Empty).Intersect(VariantesParaBusca(b ?? string.Empty)).Any();

        private static string SoDigitos(string? telefone) =>
            new string((telefone ?? string.Empty).Where(char.IsDigit).ToArray());

        public static string FormatarParaMeta(string telefone)
        {
            if (string.IsNullOrWhiteSpace(telefone))
                return telefone;

            var digitos = SoDigitos(CorrigirDdiInvertido(telefone));

            if (digitos.Length == 0)
                return telefone;

            // Com 10 ou 11 digitos, um 55 no inicio e o DDD (RS), nao o codigo do pais.
            if (digitos.Length == 10 || digitos.Length == 11)
                return $"55{digitos}";

            return digitos;
        }

        // Formas de um mesmo numero para comparar com o cadastro. A Meta costuma mandar celular
        // brasileiro antigo sem o 9 (5511 8888-8888) enquanto o cadastro tem com ele; sem isto a
        // resposta do cliente nao casava com o contato, que era criado de novo.
        public static IReadOnlyList<string> VariantesParaBusca(string telefone)
        {
            var digitos = SoDigitos(CorrigirDdiInvertido(telefone));
            if (digitos.Length == 0) return Array.Empty<string>();

            var nacional = digitos.StartsWith("55") && digitos.Length >= 12 ? digitos.Substring(2) : digitos;
            if (nacional.Length != 10 && nacional.Length != 11) return new[] { digitos };

            var ddd = nacional.Substring(0, 2);
            var numero = nacional.Substring(2);
            var formas = new List<string> { nacional };

            if (numero.Length == 9 && numero[0] == '9')
                formas.Add(ddd + numero.Substring(1));
            // So celular (6 a 9) ganha o 9: em telefone fixo ele formaria outro numero.
            else if (numero.Length == 8 && numero[0] >= '6')
                formas.Add(ddd + "9" + numero);

            // A forma invertida entra para achar cadastro antigo que ainda esta gravado assim.
            return formas.SelectMany(f => new[] { f, "55" + f, f.Substring(0, 2) + "55" + f.Substring(2) })
                .Append(digitos).Distinct().ToList();
        }

        // Para onde mandar uma resposta livre (Chat). A janela de 24h da Meta e do numero que o
        // cliente usou para escrever (o wa_id, que em celular antigo vem sem o 9). Mandar texto
        // livre para a forma com o 9 da erro 131047 mesmo com o cliente tendo acabado de
        // escrever; template passa porque a Meta converte. Usa o remetente so se for o mesmo
        // numero do cadastro (com ou sem o 9).
        public static string DestinoDaResposta(string celularCadastro, string? ultimoRemetente)
        {
            if (string.IsNullOrWhiteSpace(celularCadastro)) return celularCadastro;

            var remetente = SoDigitos(ultimoRemetente);
            return remetente.Length > 0 && VariantesParaBusca(celularCadastro).Contains(remetente)
                ? remetente
                : CorrigirDdiInvertido(celularCadastro);
        }
    }
}
