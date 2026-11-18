# QA Playwright C#

Projeto de automação de testes Web e API com C# e Playwright .NET. Os testes Web usam Page Object Model (POM), NUnit e SauceDemo; os testes de API usam o `APIRequestContext` do Playwright com o serviço público Restful-Booker.

## Tecnologias

- .NET 10 / C#
- Microsoft.Playwright.NUnit
- NUnit
- Playwright `APIRequestContext`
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
    │   └── CheckoutTest.cs
    └── Api/
        └── BookingApiTest.cs
```

## Pré-requisitos

- .NET SDK 10
- PowerShell 7 (`pwsh`) para executar o instalador do Playwright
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

Todos os testes:

```bash
dotnet test QaPlaywrightCsharp.slnx
```

Filtrar por categoria NUnit:

```bash
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Smoke"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Regression"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Web"
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Api"
```

`Smoke` é um subconjunto rápido dos fluxos Web críticos. `Regression` inclui a suíte completa. As categorias `Web` e `Api` separam os testes pela camada exercitada.

Para gerar TRX localmente e separar Web de API:

```bash
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Web" --logger "trx;LogFileName=web.trx" --results-directory TestResults/Web
dotnet test QaPlaywrightCsharp.slnx --filter "TestCategory=Api" --logger "trx;LogFileName=api.trx" --results-directory TestResults/Api
```

## GitHub Actions

O workflow `.github/workflows/tests.yml` roda em `ubuntu-latest` para `push`, `pull_request` e execução manual. Ele configura o .NET 10, restaura e compila a solução, instala Chromium com dependências Linux, executa Web e API separadamente com filtros NUnit e publica os arquivos TRX como artifact mesmo quando algum teste falha.

## API pública

Os testes de API dependem do Restful-Booker público em `https://restful-booker.herokuapp.com/`. Disponibilidade, latência e dados desse serviço estão fora do controle do projeto; por isso, uma indisponibilidade externa pode fazer os testes de API falharem. Os cenários de criação usam nomes exclusivos e consultam o recurso recém-criado pelo identificador retornado.
