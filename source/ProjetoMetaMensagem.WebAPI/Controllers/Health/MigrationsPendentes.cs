namespace ProjetoMetaMensagem.WebAPI.Controllers.Health
{
    // DDL das migrations que o endpoint /api/health/aplicar-schema sabe executar.
    //
    // O SQL fica AQUI, versionado no codigo -- o endpoint nunca executa comando vindo da
    // requisicao. Quem chama escolhe no maximo QUAIS destas rodar, jamais o que elas fazem.
    //
    // Cada item so roda se a checagem (Tabela/Coluna) apontar que ainda falta, entao chamar
    // duas vezes nao quebra nada. Ao criar uma migration nova, acrescente aqui e em
    // EsquemaEsperado -- as duas listas juntas fazem "conferir" e "consertar" andarem par a par.
    public static class MigrationsPendentes
    {
        // Sql roda so quando a Coluna (ou a Tabela, se Coluna for nula) nao existe ainda.
        public record Item(string Migration, string Tabela, string? Coluna, string Sql);

        public static readonly Item[] Itens =
        {
            // Sem esta coluna a consulta unificada da conversa (MensagemRecebida + HistoricoDisparo)
            // estoura "Invalid column name 'MotivoFalha'" e o chat nao carrega nenhuma mensagem.
            new("BD/25", "HistoricoDisparo", "MotivoFalha",
                "ALTER TABLE HistoricoDisparo ADD MotivoFalha NVARCHAR(500) NULL;"),

            new("BD/31", "FluxoEtapa", "VariavelSaida",
                "ALTER TABLE FluxoEtapa ADD VariavelSaida NVARCHAR(100) NULL;"),

            new("BD/32", "FluxoEtapa", "Botao1",
                "ALTER TABLE FluxoEtapa ADD Botao1 NVARCHAR(20) NULL;"),

            new("BD/32", "FluxoEtapa", "Botao2",
                "ALTER TABLE FluxoEtapa ADD Botao2 NVARCHAR(20) NULL;"),

            new("BD/33", "MensagemRecebida", "WamidRecebido",
                "ALTER TABLE MensagemRecebida ADD WamidRecebido NVARCHAR(100) NULL;"),

            new("BD/35", "FluxoEtapa", "ProximaEtapaIdB",
                "ALTER TABLE FluxoEtapa ADD ProximaEtapaIdB UNIQUEIDENTIFIER NULL;"),

            new("BD/36", "EstadoConversa", "ProcessandoAte",
                "ALTER TABLE EstadoConversa ADD ProcessandoAte DATETIME NULL;"),

            new("BD/37", "Numero", "TokenExpiraEm",
                "ALTER TABLE Numero ADD TokenExpiraEm DATETIME NULL;"),

            new("BD/38", "EstadoConversa", "TentativasNaEtapa",
                "ALTER TABLE EstadoConversa ADD TentativasNaEtapa INT NOT NULL DEFAULT 0;"),

            new("BD/38", "EstadoConversa", "AguardandoAtendente",
                "ALTER TABLE EstadoConversa ADD AguardandoAtendente BIT NOT NULL DEFAULT 0;"),

            new("BD/39", "Fluxo", "SourceIdAnuncio",
                "ALTER TABLE Fluxo ADD SourceIdAnuncio NVARCHAR(60) NULL;"),

            // DataReferencia e VariaveisJson entraram direto no CREATE TABLE da migration 40
            // numa revisao posterior, sem ALTER incremental -- ver EsquemaEsperado.cs.
            // DataReferencia e NOT NULL: cria com default temporario, faz o backfill a partir
            // de ProximaExecucao (mesma data/hora que ja funcionava como referencia antes desta
            // coluna existir) e remove o default -- coluna nova some sem exigir um valor fixo
            // artificial nem quebrar linha ja existente.
            // UPDATE por EXEC pelo mesmo motivo da BD/52: sem isso o lote inteiro e recusado na
            // compilacao ("Invalid column name 'DataReferencia'") e nem o ALTER roda.
            new("BD/40", "Agendamento", "DataReferencia",
                @"ALTER TABLE Agendamento ADD DataReferencia DATETIME NOT NULL
                    CONSTRAINT DF_Agendamento_DataReferencia DEFAULT ('19000101');
                  EXEC('UPDATE Agendamento SET DataReferencia = ProximaExecucao WHERE DataReferencia = ''19000101''');
                  ALTER TABLE Agendamento DROP CONSTRAINT DF_Agendamento_DataReferencia;"),

            new("BD/40", "Agendamento", "VariaveisJson",
                "ALTER TABLE Agendamento ADD VariaveisJson NVARCHAR(MAX) NULL;"),

            new("BD/41", "Agendamento", "DiasSemana",
                "ALTER TABLE Agendamento ADD DiasSemana NVARCHAR(20) NULL;"),

            new("BD/41", "Agendamento", "DiaDoMes",
                "ALTER TABLE Agendamento ADD DiaDoMes INT NULL;"),

            new("BD/46", "Parametro", null,
                @"CREATE TABLE Parametro (
                    Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
                    EmpresaId UNIQUEIDENTIFIER NOT NULL,
                    Nome NVARCHAR(100) NOT NULL,
                    Descricao NVARCHAR(255) NULL,
                    Tipo NVARCHAR(20) NOT NULL,
                    Valor NVARCHAR(500) NOT NULL,
                    DataCriacao DATETIME DEFAULT GETDATE(),
                    CONSTRAINT FK_Parametro_Empresa FOREIGN KEY (EmpresaId) REFERENCES Empresa(Id),
                    CONSTRAINT UQ_Parametro_Empresa_Nome UNIQUE (EmpresaId, Nome)
                  );"),

            new("BD/47", "Template", "GeraCobranca",
                "ALTER TABLE Template ADD GeraCobranca BIT NOT NULL DEFAULT (0);"),

            // CobrancaCliente depende de Contato/Template/HistoricoDisparo ja existirem -- todos
            // anteriores a esta migration, entao a ordem do array e suficiente.
            new("BD/48", "CobrancaCliente", null,
                @"CREATE TABLE CobrancaCliente (
                    Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
                    EmpresaId UNIQUEIDENTIFIER NOT NULL,
                    ContatoId UNIQUEIDENTIFIER NOT NULL,
                    TemplateId UNIQUEIDENTIFIER NOT NULL,
                    HistoricoDisparoId UNIQUEIDENTIFIER NOT NULL,
                    Valor DECIMAL(10,2) NOT NULL,
                    DataVencimento DATETIME NOT NULL,
                    Status NVARCHAR(20) NOT NULL DEFAULT ('PENDENTE'),
                    DataPagamento DATETIME NULL,
                    UtmContentCakto NVARCHAR(100) NULL,
                    EventoIdCakto NVARCHAR(100) NULL,
                    DataCriacao DATETIME NOT NULL DEFAULT (GETDATE()),
                    DataAtualizacao DATETIME NULL,
                    CONSTRAINT FK_CobrancaCliente_Empresa FOREIGN KEY (EmpresaId) REFERENCES Empresa(Id),
                    CONSTRAINT FK_CobrancaCliente_Contato FOREIGN KEY (ContatoId) REFERENCES Contato(Id),
                    CONSTRAINT FK_CobrancaCliente_Template FOREIGN KEY (TemplateId) REFERENCES Template(Id),
                    CONSTRAINT FK_CobrancaCliente_HistoricoDisparo FOREIGN KEY (HistoricoDisparoId) REFERENCES HistoricoDisparo(Id)
                  );
                  CREATE INDEX IX_CobrancaCliente_Empresa_Status ON CobrancaCliente (EmpresaId, Status, DataVencimento);"),

            new("BD/49", "Template", "NomeExibicao",
                "ALTER TABLE Template ADD NomeExibicao NVARCHAR(255) NULL;"),

            new("BD/50", "Contato", "Telefone2",
                "ALTER TABLE Contato ADD Telefone2 NVARCHAR(50) NULL;"),

            new("BD/51", "DadosBancariosEmpresa", null,
                @"CREATE TABLE DadosBancariosEmpresa (
                    EmpresaId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    Banco NVARCHAR(3) NOT NULL DEFAULT ('341'),
                    Agencia NVARCHAR(10) NULL,
                    Conta NVARCHAR(20) NULL,
                    ContaDigito NVARCHAR(2) NULL,
                    TitularNome NVARCHAR(255) NULL,
                    TitularDocumento NVARCHAR(14) NULL,
                    TipoChavePix NVARCHAR(20) NULL,
                    ChavePix NVARCHAR(100) NULL,
                    Ambiente NVARCHAR(20) NOT NULL DEFAULT ('SANDBOX'),
                    ClientId NVARCHAR(100) NULL,
                    ClientSecretCriptografado NVARCHAR(MAX) NULL,
                    CertificadoPem NVARCHAR(MAX) NULL,
                    ChavePrivadaCriptografada NVARCHAR(MAX) NULL,
                    CertificadoValidoAte DATETIME NULL,
                    CertificadoTitular NVARCHAR(500) NULL,
                    CobrancaPixAtiva BIT NOT NULL DEFAULT (0),
                    DataCriacao DATETIME NOT NULL DEFAULT (GETDATE()),
                    DataAtualizacao DATETIME NULL,
                    CONSTRAINT FK_DadosBancariosEmpresa_Empresa FOREIGN KEY (EmpresaId) REFERENCES Empresa(Id) ON DELETE CASCADE
                  );"),

            // Colunas do Pix entram juntas (um ALTER so); a checagem pela primeira basta. O indice
            // vai por EXEC: no mesmo lote o SQL Server compila o CREATE INDEX antes do ALTER rodar
            // e recusa com "Invalid column name 'Txid'".
            new("BD/52", "CobrancaCliente", "Txid",
                @"ALTER TABLE CobrancaCliente ADD
                    Txid NVARCHAR(35) NULL,
                    PixCopiaECola NVARCHAR(512) NULL,
                    PixExpiraEm DATETIME NULL,
                    Multa DECIMAL(10,2) NULL,
                    Juros DECIMAL(10,2) NULL,
                    ValorCobrado DECIMAL(10,2) NULL,
                    ValorPago DECIMAL(10,2) NULL,
                    EndToEndId NVARCHAR(50) NULL;
                  EXEC('CREATE INDEX IX_CobrancaCliente_Txid ON CobrancaCliente (Txid) WHERE Txid IS NOT NULL');"),

            // UPDATE por EXEC pelo mesmo motivo do indice da BD/52 (coluna criada no mesmo lote).
            new("BD/53", "DadosBancariosEmpresa", "ComissaoTipo",
                @"ALTER TABLE DadosBancariosEmpresa ADD
                    ComissaoTipo NVARCHAR(20) NULL,
                    ComissaoValor DECIMAL(10,2) NULL;
                  EXEC('UPDATE DadosBancariosEmpresa SET CobrancaPixAtiva = 0, DataAtualizacao = GETDATE()
                        WHERE CobrancaPixAtiva = 1 AND ComissaoTipo IS NULL');"),

            new("BD/53", "CobrancaCliente", "ValorComissao",
                @"ALTER TABLE CobrancaCliente ADD
                    ValorComissao DECIMAL(10,2) NULL,
                    ValorRepasse DECIMAL(10,2) NULL;"),

            // UPDATE por EXEC pelo mesmo motivo da BD/53.
            new("BD/54", "DadosBancariosEmpresa", "AsaasWalletId",
                @"ALTER TABLE DadosBancariosEmpresa ADD
                    AsaasContaId NVARCHAR(50) NULL,
                    AsaasWalletId NVARCHAR(50) NULL,
                    AsaasApiKeyCriptografada NVARCHAR(MAX) NULL,
                    AsaasContaCriadaEm DATETIME NULL;
                  EXEC('UPDATE DadosBancariosEmpresa SET CobrancaPixAtiva = 0, DataAtualizacao = GETDATE()
                        WHERE CobrancaPixAtiva = 1 AND AsaasWalletId IS NULL');"),

            new("BD/54", "CobrancaCliente", "PixIdExterno",
                "ALTER TABLE CobrancaCliente ADD PixIdExterno NVARCHAR(50) NULL;"),

            new("BD/54", "Contato", "CpfCnpj",
                "ALTER TABLE Contato ADD CpfCnpj NVARCHAR(14) NULL;"),

            new("BD/55", "TemplateGatilho", null,
                @"CREATE TABLE TemplateGatilho (
                    Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
                    EmpresaId UNIQUEIDENTIFIER NOT NULL,
                    TemplateId UNIQUEIDENTIFIER NOT NULL,
                    Tipo NVARCHAR(30) NOT NULL,
                    DiasAtraso INT NULL,
                    VariaveisJson NVARCHAR(MAX) NULL,
                    Ativo BIT NOT NULL DEFAULT (1),
                    DataCriacao DATETIME NOT NULL DEFAULT (GETDATE()),
                    DataAtualizacao DATETIME NULL,
                    CONSTRAINT FK_TemplateGatilho_Empresa FOREIGN KEY (EmpresaId) REFERENCES Empresa(Id),
                    CONSTRAINT FK_TemplateGatilho_Template FOREIGN KEY (TemplateId) REFERENCES Template(Id) ON DELETE CASCADE,
                    CONSTRAINT UQ_TemplateGatilho_Template_Tipo UNIQUE (TemplateId, Tipo)
                );"),

            new("BD/55", "TemplateGatilhoEnvio", null,
                @"CREATE TABLE TemplateGatilhoEnvio (
                    GatilhoId UNIQUEIDENTIFIER NOT NULL,
                    CobrancaClienteId UNIQUEIDENTIFIER NOT NULL,
                    DataEnvio DATETIME NOT NULL DEFAULT (GETDATE()),
                    CONSTRAINT PK_TemplateGatilhoEnvio PRIMARY KEY (GatilhoId, CobrancaClienteId),
                    CONSTRAINT FK_TemplateGatilhoEnvio_Gatilho FOREIGN KEY (GatilhoId) REFERENCES TemplateGatilho(Id) ON DELETE CASCADE
                );"),

            new("BD/56", "Contato", "Ativo",
                "ALTER TABLE Contato ADD Ativo BIT NOT NULL CONSTRAINT DF_Contato_Ativo DEFAULT (1);"),

            new("BD/56", "Contato", "DataInativacao",
                "ALTER TABLE Contato ADD DataInativacao DATETIME NULL;"),

            new("BD/57", "DadosBancariosEmpresa", "RecebimentoNaPlataforma",
                @"ALTER TABLE DadosBancariosEmpresa ADD RecebimentoNaPlataforma BIT NOT NULL
                    CONSTRAINT DF_DadosBancariosEmpresa_RecebimentoNaPlataforma DEFAULT (0);"),

            new("BD/57", "CobrancaCliente", "RecebidaNaPlataforma",
                @"ALTER TABLE CobrancaCliente ADD RecebidaNaPlataforma BIT NOT NULL
                    CONSTRAINT DF_CobrancaCliente_RecebidaNaPlataforma DEFAULT (0);"),

            new("BD/58", "CobrancaCliente", "Provedor",
                "ALTER TABLE CobrancaCliente ADD Provedor NVARCHAR(20) NULL;"),

            new("BD/58", "CobrancaCliente", "LinkPagamentoExterno",
                "ALTER TABLE CobrancaCliente ADD LinkPagamentoExterno NVARCHAR(500) NULL;"),

            new("BD/59", "DadosBancariosEmpresa", "ProvedorRecebimento",
                @"ALTER TABLE DadosBancariosEmpresa ADD ProvedorRecebimento NVARCHAR(20) NOT NULL
                    CONSTRAINT DF_DadosBancariosEmpresa_ProvedorRecebimento DEFAULT ('MERCADOPAGO');"),

            new("BD/59", "DadosBancariosEmpresa", "MercadoPagoUserId",
                @"ALTER TABLE DadosBancariosEmpresa ADD
                    MercadoPagoUserId NVARCHAR(50) NULL,
                    MercadoPagoAccessTokenCriptografado NVARCHAR(MAX) NULL,
                    MercadoPagoRefreshTokenCriptografado NVARCHAR(MAX) NULL,
                    MercadoPagoTokenExpiraEm DATETIME NULL,
                    MercadoPagoConectadoEm DATETIME NULL;"),

            new("BD/60", "Template", "Ativo",
                "ALTER TABLE Template ADD Ativo BIT NOT NULL CONSTRAINT DF_Template_Ativo DEFAULT (1);"),

            new("BD/60", "Template", "DataInativacao",
                "ALTER TABLE Template ADD DataInativacao DATETIME NULL;"),

            new("BD/61", "CobrancaCliente", "Ativo",
                "ALTER TABLE CobrancaCliente ADD Ativo BIT NOT NULL CONSTRAINT DF_CobrancaCliente_Ativo DEFAULT (1);"),

            new("BD/61", "CobrancaCliente", "DataInativacao",
                "ALTER TABLE CobrancaCliente ADD DataInativacao DATETIME NULL;"),

            new("BD/62", "DisparoLote", null,
                @"CREATE TABLE DisparoLote (
                    Id UNIQUEIDENTIFIER PRIMARY KEY,
                    EmpresaId UNIQUEIDENTIFIER NOT NULL,
                    TemplateId UNIQUEIDENTIFIER NOT NULL,
                    ChaveIdempotencia UNIQUEIDENTIFIER NOT NULL,
                    VariaveisJson NVARCHAR(MAX) NULL,
                    ParametroHeaderMediaUrl NVARCHAR(1000) NULL,
                    ParametrosButtonJson NVARCHAR(MAX) NULL,
                    DataCriacao DATETIME NOT NULL,
                    CONSTRAINT FK_DisparoLote_Empresa FOREIGN KEY (EmpresaId) REFERENCES Empresa(Id),
                    CONSTRAINT FK_DisparoLote_Template FOREIGN KEY (TemplateId) REFERENCES Template(Id),
                    CONSTRAINT UQ_DisparoLote_Chave UNIQUE (EmpresaId, ChaveIdempotencia)
                  );
                  CREATE INDEX IX_DisparoLote_Empresa_Data ON DisparoLote (EmpresaId, DataCriacao DESC);"),

            new("BD/62", "DisparoLoteItem", null,
                @"CREATE TABLE DisparoLoteItem (
                    Id UNIQUEIDENTIFIER PRIMARY KEY,
                    LoteId UNIQUEIDENTIFIER NOT NULL,
                    ContatoId UNIQUEIDENTIFIER NOT NULL,
                    Ordem INT NOT NULL,
                    Status NVARCHAR(20) NOT NULL,
                    Tentativas INT NOT NULL CONSTRAINT DF_DisparoLoteItem_Tentativas DEFAULT (0),
                    ProximaTentativaEm DATETIME NOT NULL,
                    ReservadoAte DATETIME NULL,
                    Erro NVARCHAR(1000) NULL,
                    EnvioJson NVARCHAR(MAX) NULL,
                    CobrancaJson NVARCHAR(MAX) NULL,
                    DataAtualizacao DATETIME NULL,
                    CONSTRAINT FK_DisparoLoteItem_Lote FOREIGN KEY (LoteId) REFERENCES DisparoLote(Id) ON DELETE CASCADE,
                    CONSTRAINT FK_DisparoLoteItem_Contato FOREIGN KEY (ContatoId) REFERENCES Contato(Id),
                    CONSTRAINT UQ_DisparoLoteItem_Lote_Contato UNIQUE (LoteId, ContatoId)
                  );
                  CREATE INDEX IX_DisparoLoteItem_Fila ON DisparoLoteItem (Status, ProximaTentativaEm, Ordem);
                  CREATE INDEX IX_DisparoLoteItem_Contato ON DisparoLoteItem (ContatoId, Status);"),

            new("BD/63", "HistoricoDisparo", "UsuarioId",
                "ALTER TABLE HistoricoDisparo ADD UsuarioId UNIQUEIDENTIFIER NULL;"),

            new("BD/63", "DisparoLote", "UsuarioId",
                "ALTER TABLE DisparoLote ADD UsuarioId UNIQUEIDENTIFIER NULL;"),
        };
    }
}
