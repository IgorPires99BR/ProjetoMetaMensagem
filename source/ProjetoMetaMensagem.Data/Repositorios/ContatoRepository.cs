using Dapper;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Interfaces.Repositorios;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Data.Repositorios
{
    public class ContatoRepository : IContatoRepository
    {
        private readonly DbSession _session;

        public ContatoRepository(DbSession session)
        {
            _session = session;
        }

        public async Task Incluir(Contato contato)
        {
            // Grava o Id gerado pela aplicacao em vez de deixar o DEFAULT (newid()) da coluna
            // decidir: antes o Contato saia daqui com um Guid que nao existia no banco, porque
            // o INSERT omitia a coluna e o banco criava outro. Ninguem usava esse Id ainda, mas
            // era uma armadilha pra primeira tela que precisasse do contato recem-criado.
            //
            // O SELECT SCOPE_IDENTITY() que existia aqui era resto de outro modelo: Contato.Id e
            // uniqueidentifier e nao identity, entao sempre devolvia NULL.
            var sql = $@"
                INSERT INTO {nameof(Contato)} (
                    {nameof(Contato.Id)},
                    {nameof(Contato.UsuarioId)},
                    {nameof(Contato.EmpresaId)},
                    {nameof(Contato.Telefone)},
                    {nameof(Contato.Telefone2)},
                    {nameof(Contato.NomeContato)},
                    {nameof(Contato.Email)},
                    {nameof(Contato.NomeCliente)},
                    {nameof(Contato.CpfCnpj)},
                    {nameof(Contato.DiaVencimento)},
                    {nameof(Contato.TaxaJuros)},
                    {nameof(Contato.TaxaJurosMensal)},
                    {nameof(Contato.ValorFatura)},
                    {nameof(Contato.DataCriacao)}
                )
                VALUES (
                    @Id, @UsuarioId, @EmpresaId, @Telefone, @Telefone2, @NomeContato, @Email, @NomeCliente,
                    @CpfCnpj, @DiaVencimento, @TaxaJuros, @TaxaJurosMensal, @ValorFatura, @DataCriacao
                );";

            var parameters = new
            {
                contato.Id,
                contato.UsuarioId,
                contato.EmpresaId,
                contato.Telefone,
                contato.Telefone2,
                contato.NomeContato,
                contato.Email,
                contato.NomeCliente,
                contato.CpfCnpj,
                contato.DiaVencimento,
                contato.TaxaJuros,
                contato.TaxaJurosMensal,
                contato.ValorFatura,
                DataCriacao = DateTimeOffset.Now
            };

            await _session.Connection.ExecuteAsync(sql, parameters, transaction: _session.Transaction);
        }

        // Recorte de empresa aplicado direto no WHERE. Antes o UPDATE/DELETE casava so pelo Id,
        // entao bastava conhecer (ou adivinhar) o id pra alterar/apagar contato de outra empresa.
        private const string RecorteDaEmpresa = @"
              AND (@EmpresaIdSolicitante IS NULL OR EmpresaId = @EmpresaIdSolicitante)";

        public async Task<int> Alterar(Contato contato, Guid? empresaIdSolicitante)
        {
            var sql = $@"
                UPDATE {nameof(Contato)}
                SET
                    {nameof(Contato.Telefone)} = @Telefone,
                    {nameof(Contato.Telefone2)} = @Telefone2,
                    {nameof(Contato.NomeContato)} = @NomeContato,
                    {nameof(Contato.Email)} = @Email,
                    {nameof(Contato.NomeCliente)} = @NomeCliente,
                    {nameof(Contato.CpfCnpj)} = @CpfCnpj,
                    {nameof(Contato.DiaVencimento)} = @DiaVencimento,
                    {nameof(Contato.TaxaJuros)} = @TaxaJuros,
                    {nameof(Contato.TaxaJurosMensal)} = @TaxaJurosMensal,
                    {nameof(Contato.ValorFatura)} = @ValorFatura
                WHERE {nameof(Contato.Id)} = @Id
                {RecorteDaEmpresa}";

            return await _session.Connection.ExecuteAsync(sql,
                new
                {
                    contato.Id,
                    contato.Telefone,
                    contato.Telefone2,
                    contato.NomeContato,
                    contato.Email,
                    contato.NomeCliente,
                    contato.CpfCnpj,
                    contato.DiaVencimento,
                    contato.TaxaJuros,
                    contato.TaxaJurosMensal,
                    contato.ValorFatura,
                    EmpresaIdSolicitante = empresaIdSolicitante
                },
                transaction: _session.Transaction);
        }

        public async Task<ResultadoExclusaoContato> Excluir(string id, Guid? empresaIdSolicitante)
        {
            // Tenta apagar de verdade e, se alguma FK barrar (547: ja tem disparo, conversa,
            // cobranca, tag...), so inativa -- apagar levaria o historico junto, e todas as FKs
            // pra Contato sao NO ACTION justamente pra isso nao acontecer. Deixar o banco decidir
            // evita manter aqui uma lista de tabelas dependentes que fica velha a cada migration.
            // Com XACT_ABORT OFF (padrao do SqlClient) o erro desfaz so o DELETE, nao a transacao.
            var sql = $@"
                DECLARE @Resultado INT = {(int)ResultadoExclusaoContato.NaoEncontrado};

                IF EXISTS (SELECT 1 FROM {nameof(Contato)}
                           WHERE {nameof(Contato.Id)} = @Id AND {nameof(Contato.Ativo)} = 1
                           {RecorteDaEmpresa})
                BEGIN
                    BEGIN TRY
                        DELETE FROM {nameof(Contato)}
                        WHERE {nameof(Contato.Id)} = @Id
                        {RecorteDaEmpresa};
                        SET @Resultado = {(int)ResultadoExclusaoContato.Excluido};
                    END TRY
                    BEGIN CATCH
                        IF ERROR_NUMBER() <> 547 OR XACT_STATE() = -1 THROW;

                        UPDATE {nameof(Contato)}
                        SET {nameof(Contato.Ativo)} = 0,
                            {nameof(Contato.DataInativacao)} = GETDATE()
                        WHERE {nameof(Contato.Id)} = @Id
                        {RecorteDaEmpresa};
                        SET @Resultado = {(int)ResultadoExclusaoContato.Inativado};
                    END CATCH
                END

                SELECT @Resultado;";

            return (ResultadoExclusaoContato)await _session.Connection.ExecuteScalarAsync<int>(sql,
                new { Id = id, EmpresaIdSolicitante = empresaIdSolicitante },
                transaction: _session.Transaction);
        }

        public async Task<int> Reativar(Guid id, Guid? empresaIdSolicitante)
        {
            var sql = $@"
                UPDATE {nameof(Contato)}
                SET {nameof(Contato.Ativo)} = 1,
                    {nameof(Contato.DataInativacao)} = NULL
                WHERE {nameof(Contato.Id)} = @Id AND {nameof(Contato.Ativo)} = 0
                {RecorteDaEmpresa}";

            return await _session.Connection.ExecuteAsync(sql,
                new { Id = id, EmpresaIdSolicitante = empresaIdSolicitante },
                transaction: _session.Transaction);
        }

        public async Task<Contato?> ObterPorTelefone(Guid empresaId, string telefone)
        {
            // Normaliza os dois lados pra digitos apenas, ja que a Meta manda o "from" sempre
            // sem "+"/espacos, mas o cadastro manual do Contato pode ter formatacao.
            //
            // Varios contatos podem dividir o mesmo numero (uma pessoa que responde por varias
            // empresas do cliente). Antes o TOP 1 implicito devolvia um deles sem criterio, e a
            // resposta do cliente caia num contato qualquer. Agora vence, nesta ordem:
            //  1. o contato com conversa de flow em andamento (nao se perde o fio do bot no meio
            //     do atendimento so porque outro contato do mesmo numero recebeu uma cobranca);
            //  2. o contato pra quem mais recentemente ENVIAMOS algo -- e a esse envio que o
            //     cliente esta respondendo;
            //  3. o cadastro mais antigo, so pra o resultado ser sempre o mesmo.
            //
            // Telefone2 tambem casa: o segundo socio que responde um disparo e o mesmo contato,
            // nao um lead novo a ser criado. Quem tem o numero como principal vem antes.
            //
            // Contato inativo (excluido pela tela) nao casa: quem voltar a escrever entra como
            // contato novo, visivel na lista, em vez de cair num cadastro que ninguem enxerga.
            var sql = @"
        SELECT TOP 1 c.* FROM Contato c
        WHERE c.EmpresaId = @EmpresaId
          AND c.Ativo = 1
          AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones
               OR REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone2, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones)
        ORDER BY
          CASE WHEN REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones
               THEN 0 ELSE 1 END,
          CASE WHEN EXISTS (SELECT 1 FROM EstadoConversa e
                            WHERE e.EmpresaId = c.EmpresaId AND e.ContatoId = c.Id AND e.Finalizado = 0)
               THEN 0 ELSE 1 END,
          (SELECT MAX(h.DataEnvio) FROM HistoricoDisparo h
           WHERE h.EmpresaId = c.EmpresaId AND h.ContatoId = c.Id) DESC,
          c.DataCriacao ASC,
          c.Id";

            var telefones = ProjetoMetaMensagem.Dominio.Helpers.TelefoneHelper.VariantesParaBusca(telefone);
            if (telefones.Count == 0) return null;

            return await _session.Connection.QueryFirstOrDefaultAsync<Contato>(
                sql,
                new { EmpresaId = empresaId, Telefones = telefones },
                transaction: _session.Transaction
            );
        }

        public async Task<IEnumerable<Guid>> ObterEmpresasComTelefone(IEnumerable<Guid> empresas, IEnumerable<string> telefones)
        {
            var sql = @"
                SELECT DISTINCT c.EmpresaId FROM Contato c
                WHERE c.EmpresaId IN @Empresas
                  AND c.Ativo = 1
                  AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones
                       OR REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone2, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones)";

            return await _session.Connection.QueryAsync<Guid>(sql,
                new { Empresas = empresas, Telefones = telefones }, transaction: _session.Transaction);
        }

        public async Task<Contato?> ObterPorId(Guid id, Guid? empresaIdSolicitante)
        {
            var sql = $@"
                SELECT * FROM {nameof(Contato)}
                WHERE {nameof(Contato.Id)} = @Id
                {RecorteDaEmpresa}";

            return await _session.Connection.QueryFirstOrDefaultAsync<Contato>(sql,
                new { Id = id, EmpresaIdSolicitante = empresaIdSolicitante },
                transaction: _session.Transaction);
        }

        public async Task<IEnumerable<Contato>> ObterPorEmpresa(Guid? empresaId, bool apenasInativos = false)
        {
            // null = conta de plataforma, ve contatos de todas as empresas de uma vez.
            // Ordem pedida pelo Igor para as telas de Contatos, Disparos e Agendamentos (todas
            // usam esta lista): pelo cliente (titular da fatura), e quem nao tem cliente por ultimo.
            // Inativos ficam fora dessas telas; so a aba de inativos (pra reativar) os pede.
            var sql = @"
                SELECT * FROM Contato
                WHERE (@EmpresaId IS NULL OR EmpresaId = @EmpresaId)
                  AND Ativo = @Ativo
                ORDER BY
                    CASE WHEN NULLIF(LTRIM(RTRIM(NomeCliente)), '') IS NULL THEN 1 ELSE 0 END,
                    NomeCliente, NomeContato";

            return await _session.Connection.QueryAsync<Contato>(sql,
                new { EmpresaId = empresaId, Ativo = !apenasInativos },
                transaction: _session.Transaction);
        }

        public async Task<IEnumerable<Contato>> ObterPorIds(Guid empresaId, IEnumerable<Guid> ids)
        {
            var idsLista = ids.Distinct().ToList();
            if (idsLista.Count == 0) return Enumerable.Empty<Contato>();

            var sql = @"
                SELECT * FROM Contato
                WHERE EmpresaId = @EmpresaId AND Id IN @Ids";

            return await _session.Connection.QueryAsync<Contato>(
                sql,
                new { EmpresaId = empresaId, Ids = idsLista },
                transaction: _session.Transaction);
        }

        // Condicao no proprio UPDATE: um nome digitado na tela entre a leitura e aqui nao e sobrescrito.
        public async Task<int> PreencherNomeSeVazio(Guid id, string nome)
        {
            var sql = @"
                UPDATE Contato
                SET NomeContato = LEFT(@Nome, 255)
                WHERE Id = @Id
                  AND (NomeContato IS NULL OR LTRIM(RTRIM(NomeContato)) = '' OR NomeContato = Telefone)";

            return await _session.Connection.ExecuteAsync(sql, new { Id = id, Nome = nome }, transaction: _session.Transaction);
        }
    }
}
