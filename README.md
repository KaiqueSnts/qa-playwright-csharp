# QA Playwright C#

Projeto de automação de testes Web e API com C# e Playwright .NET. Os testes Web usam Page Object Model (POM), NUnit e SauceDemo; os testes de API usam o `APIRequestContext` do Playwright com o serviço público Restful-Booker.

## Tecnologias

- .NET 10 / C#
- Microsoft.Playwright.NUnit
- NUnit
- Playwright `APIRequestContext`
- Python 3.11+ standard library for reporting and sanitizer tests
- GitHub Actions

## Estrutura

```text
QaPlaywrightCsharp.Tests/
├── Pages/
│   ├── LoginPage.cs
│   ├── InventoryPage.cs
│   ├── CartPage.cs
│   └── CheckoutPage.cs
└── Tests/
    ├── Web/
    │   ├── LoginTest.cs
    │   ├── InventoryTest.cs
    │   ├── CartTest.cs
    │   ├── CheckoutTest.cs
    │   ├── AdvancedE2ETest.cs
    │   └── KnownDefectTest.cs
    └── Api/
        └── BookingApiTest.cs
```

The repository also contains `tools/sanitize_trx.py` and its standard-library tests under `tools/tests/`.

## Pré-requisitos

- .NET SDK 10
- PowerShell 7 (`pwsh`) para executar o instalador do Playwright
- Python 3.11+ para os testes de relatórios e sanitização
- Conexão de rede para baixar dependências/navegador e acessar os sites testados

## Instalação

Na raiz do repositório:

```powershell
dotnet restore QaPlaywrightCsharp.slnx
dotnet build QaPlaywrightCsharp.slnx
pwsh QaPlaywrightCsharp.Tests/bin/Debug/net10.0/playwright.ps1 install chromium
```

No Linux/CI, instale também as dependências do sistema:

```bash
pwsh QaPlaywrightCsharp.Tests/bin/Debug/net10.0/playwright.ps1 install --with-deps chromium
```

## Executar testes

Suíte padrão (a reprodução de defeitos conhecidos exige seleção explícita):

```bash
dotnet test QaPlaywrightCsharp.slnx
```

Filtrar por categoria NUnit:

```bash
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Smoke"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Regression"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Web"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Api"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=E2E"
```

`Smoke` é um subconjunto dos fluxos críticos. `Regression` inclui os 28 testes funcionais atuais. `Web` e `Api` separam a camada exercitada; `E2E` seleciona os cinco fluxos integrados em `AdvancedE2ETest`.

Para gerar TRX localmente e separar Web de API:

```bash
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Web" --logger "trx;LogFileName=web.trx" --results-directory TestResults/Web
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Api" --logger "trx;LogFileName=api.trx" --results-directory TestResults/Api
```

## GitHub Actions

O workflow [Regression](.github/workflows/tests.yml) roda em Ubuntu para `push`, `pull_request` e execução manual. Os filtros selecionam 24 casos Web e quatro de API. A execução mantém o código de saída do NUnit e registra somente status e contagens seguras no console. O artifact `hub-safe-test-results` contém exclusivamente os dois TRX canônicos após validação do inventário, namespace e estrutura. O conversor do QA Automation Hub usa esses TRX para gerar JSON normalizado.

## API pública

Os testes de API dependem do Restful-Booker público em `https://restful-booker.herokuapp.com/`. Disponibilidade, latência e dados desse serviço estão fora do controle do projeto. Os cenários de criação usam nomes fictícios exclusivos. Antes do DELETE, o teardown consulta a reserva pelo ID e só prossegue se os dois marcadores coincidirem. Se a reserva já não existir, registra essa condição. Uma divergência impede o DELETE e gera um diagnóstico seguro. O serviço não fornece uma operação atômica de verificação e exclusão, então permanece uma janela de concorrência entre GET e DELETE.

## Screenshots e traces de falhas Web

Os testes Web herdam de `WebTestBase`, que inicia o tracing no `BrowserContext` fornecido pelo `PageTest`. Em testes aprovados, o trace é encerrado sem arquivo. Em falhas, o projeto grava um screenshot de página inteira (`screenshot.png`) e um trace (`trace.zip`) em `TestEvidence/Failures/<teste>_<id-único>/`, e os anexa ao resultado NUnit. Os screenshots mascaram inputs, textareas e campos editáveis. Erros de captura são registrados e não convertem a falha original em aprovação.

Por padrão, as evidências Web ficam em `TestEvidence/Failures` na raiz do repositório. Configure `PLAYWRIGHT_EVIDENCE_DIR` com um caminho absoluto sob a pasta ignorada `TestEvidence/` ou fora de qualquer checkout Git. Caminhos que passam por links ou junções são recusados.

Capturas automáticas, traces e logs brutos ficam privados. O mascaramento de campos reduz a exposição, mas texto e outros elementos visíveis podem conter dados. O portfólio inclui apenas as capturas estáticas já revisadas. Para visualizar um trace localmente:

```powershell
pwsh QaPlaywrightCsharp.Tests/bin/Debug/net10.0/playwright.ps1 show-trace TestEvidence/Failures/<pasta-do-teste>/trace.zip
```

O TRX público sanitizado conserva os metadados de teste necessários ao QA Automation Hub, mas remove mensagens de erro, stack traces e attachments. O console do GitHub Actions mostra somente resultados agregados e códigos seguros. Para diagnóstico detalhado, rode o caso localmente e consulte seu trace. O tracing captura ações e snapshots do browser, não as assertions NUnit. Os cenários usam a conta demonstrativa do SauceDemo e dados fictícios de checkout.

## Bug Reports & Evidence

O [portfólio de defeitos](docs/bug-reports/README.md) documenta três comportamentos intencionais do perfil `problem_user` do SauceDemo, comparados com o perfil de controle `standard_user`.

- [BUG-001 — Checkout bloqueado ao preencher o sobrenome](docs/bug-reports/BUG-001.md)
- [BUG-002 — Link da mochila abre os detalhes da jaqueta](docs/bug-reports/BUG-002.md)
- [BUG-003 — Jaqueta não é adicionada ao carrinho](docs/bug-reports/BUG-003.md)

`Regression` cobre os 28 testes da suíte padrão. `KnownDefect` exige seleção explícita e compara o comportamento das duas contas em sessões independentes:

```bash
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=KnownDefect"
```

- `Reproduced` — o controle apresentou o comportamento esperado e o defeito conhecido ocorreu. O teste falha.
- `NotReproduced` — ambas as contas apresentaram o comportamento esperado. O teste passa e indica uma possível correção.
- `UnexpectedFailure` — houve falha no controle, na execução ou na coleta, ou o comportamento observado divergiu dos dois resultados previstos. O teste falha.

O portfólio inclui screenshots comparativos e extratos JSON revisados. Em cada execução local, a suíte também registra `result.json` com navegador, duração, classificação e dados observados, além de um resumo em `run.log`. As pastas `expected/` e `observed/` guardam o screenshot, o trace e o vídeo WebM de cada conta. A captura começa após o login e os screenshots mascaram os campos editáveis.

O caminho padrão é `TestEvidence/KnownDefects/<execução>/<BUG-ID>/` na raiz do repositório, localizada a partir do assembly e independente do diretório de trabalho do NUnit. A pasta é ignorada pelo Git. Para escolher outro diretório, defina **um caminho absoluto** sob `TestEvidence/` ou fora de qualquer checkout Git, sem links ou junções:

```powershell
$env:PLAYWRIGHT_KNOWN_DEFECT_EVIDENCE_DIR = Join-Path $PWD.Path 'TestEvidence/LocalKnownDefects'
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=KnownDefect"
Remove-Item Env:PLAYWRIGHT_KNOWN_DEFECT_EVIDENCE_DIR
```

O filtro local retorna código 1 quando algum defeito é reproduzido ou há uma falha inesperada. Consulte `result.json` para distinguir os dois casos. O ID de execução separa cada lote. Evidências anteriores continuam em seus caminhos originais.

### Workflow manual de defeitos conhecidos

No GitHub, depois que o workflow estiver disponível na branch padrão, abra **Actions → Known Defects → Run workflow** e selecione a branch. O [workflow Known Defects](.github/workflows/known-defects.yml) roda apenas os três casos em Ubuntu, com .NET 10 e o Chromium do pacote Playwright. Ele registra o código de saída original e cruza o TRX com os três relatórios JSON.

O resumo do job mostra a classificação por defeito e o resultado real do NUnit. O job aceita uma execução íntegra com `Reproduced` e/ou `NotReproduced`. Qualquer `UnexpectedFailure`, ausência, duplicação ou inconsistência nos resultados falha o job.

O artifact `known-defects-reviewed` tem retenção de 14 dias e contém somente o resumo, os três extratos JSON e o TRX sanitizado separado da regressão. Os arquivos brutos ficam no espaço temporário privado do runner. Códigos como `BUG-002 KD_JSON_INVALID` identificam inconsistências sem reproduzir a saída original. O TRX de regressão segue o contrato de conversão do Hub, com retenção de 14 dias.
