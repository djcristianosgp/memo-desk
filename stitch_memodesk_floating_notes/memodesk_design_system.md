---
name: "MemoDesk Fluent"
description: "Sistema de design inspirado no Windows 11 para o aplicativo desktop MemoDesk de notas flutuantes, tarefas e checklists."
---

## Overview

MemoDesk é uma ferramenta nativa de produtividade para Windows 11 focada em notas rápidas, listas de tarefas e checklists em widgets flutuantes na área de trabalho. A identidade visual combina a clareza tátil do Fluent Design — cantos arredondados suaves, superfícies em camadas Mica, bordas sutis de 1px e sombras ambientais discretas — com uma paleta profissional em Graphite Indigo e tons pastéis funcionais para fácil identificação visual de cada nota. A interface prioriza poucos cliques, legibilidade imediata e suporte completo a tema claro e escuro.

## Colors

A paleta principal utiliza **Graphite Indigo** (`#1F108E` / `#3730A3` no modo claro e `#C3C0FF` no modo escuro) sobre superfícies neutras em camadas (`surface`, `surface-container-low`, `surface-container`, `surface-container-high`) que evocam o efeito Mica do Windows 11 sem depender de ruído visual. As notas flutuantes possuem tokens dedicados (amarelo, azul, verde, rosa e personalizado) com contraste garantido para leitura prolongada.

- **Primary:** Ações principais (criar nota, fixar, salvar), indicadores ativos de navegação e foco.
- **Note Tints:** Superfícies pastéis suaves (`note-yellow`, `note-blue`, `note-green`, `note-pink`, `note-custom`) com cabeçalhos levemente mais saturados e texto escuro de alto contraste.
- **Status:** `success` para tarefas concluídas e sincronização ativa; `warning` para prazos próximos.

```yaml
colors:
  success: "#15803D"
  on-success: "#FFFFFF"
  success-container: "#DCFCE7"
  on-success-container: "#14532D"
  warning: "#B45309"
  on-warning: "#FFFFFF"
  warning-container: "#FEF3C7"
  on-warning-container: "#451A03"
  note-yellow: "#FEF9C3"
  note-yellow-header: "#FEF08A"
  on-note-yellow: "#422006"
  note-blue: "#E0F2FE"
  note-blue-header: "#BAE6FD"
  on-note-blue: "#0C4A6E"
  note-green: "#DCFCE7"
  note-green-header: "#BBF7D0"
  on-note-green: "#14532D"
  note-pink: "#FCE7F3"
  note-pink-header: "#FBCFE8"
  on-note-pink: "#500724"
  note-custom: "#EDE9FE"
  note-custom-header: "#DDD6FE"
  on-note-custom: "#2E1065"
  light:
    primary: "#1F108E"
    on-primary: "#FFFFFF"
    primary-container: "#3730A3"
    on-primary-container: "#E2DFFF"
    secondary: "#5B5A86"
    on-secondary: "#FFFFFF"
    secondary-container: "#CDCAFD"
    on-secondary-container: "#18163F"
    tertiary: "#511C00"
    on-tertiary: "#FFFFFF"
    tertiary-container: "#752C00"
    on-tertiary-container: "#FFDBCC"
    error: "#BA1A1A"
    on-error: "#FFFFFF"
    error-container: "#FFDAD6"
    on-error-container: "#93000A"
    background: "#F4F5F7"
    on-background: "#1B1B22"
    surface: "#F8F9FB"
    surface-dim: "#DCD8E3"
    surface-bright: "#FFFFFF"
    surface-container-lowest: "#FFFFFF"
    surface-container-low: "#F2F3F7"
    surface-container: "#EAECEF"
    surface-container-high: "#E2E4E9"
    surface-container-highest: "#D9DCE3"
    on-surface: "#1B1B22"
    surface-variant: "#E4E0F1"
    on-surface-variant: "#464553"
    outline: "#777584"
    outline-variant: "#D0D3DC"
    inverse-surface: "#303037"
    inverse-on-surface: "#F3EFF9"
    inverse-primary: "#C3C0FF"
  dark:
    primary: "#C3C0FF"
    on-primary: "#231691"
    primary-container: "#3730A3"
    on-primary-container: "#E2DFFF"
    secondary: "#C4C1F5"
    on-secondary: "#2D2C55"
    secondary-container: "#43426D"
    on-secondary-container: "#E2DFFF"
    tertiary: "#FFB694"
    on-tertiary: "#571F00"
    tertiary-container: "#752C00"
    on-tertiary-container: "#FFDBCC"
    error: "#FFB4AB"
    on-error: "#690005"
    error-container: "#93000A"
    on-error-container: "#FFDAD6"
    background: "#131418"
    on-background: "#E4E1EB"
    surface: "#18191E"
    surface-dim: "#131418"
    surface-bright: "#393840"
    surface-container-lowest: "#0E0F13"
    surface-container-low: "#1D1E24"
    surface-container: "#23252C"
    surface-container-high: "#2C2E36"
    surface-container-highest: "#363842"
    on-surface: "#E4E1EB"
    surface-variant: "#464553"
    on-surface-variant: "#C8C4D5"
    outline: "#918F9E"
    outline-variant: "#383A44"
    inverse-surface: "#E4E1EB"
    inverse-on-surface: "#303037"
    inverse-primary: "#544FC0"
```

## Typography

A tipografia usa **Plus Jakarta Sans** para títulos e cabeçalhos de janela, **Inter** para o corpo das notas, listas de tarefas e controles de interface, e **JetBrains Mono** para atalhos de teclado, contadores e carimbos de data/hora com `tabular-nums`.

```yaml
typography:
  display-md:
    fontFamily: "Plus Jakarta Sans"
    fontSize: 36px
    fontWeight: 700
    lineHeight: 44px
    letterSpacing: -0.5px
  display-md-mobile:
    fontFamily: "Plus Jakarta Sans"
    fontSize: 28px
    fontWeight: 700
    lineHeight: 34px
    letterSpacing: -0.25px
  headline-lg:
    fontFamily: "Plus Jakarta Sans"
    fontSize: 24px
    fontWeight: 600
    lineHeight: 32px
    letterSpacing: -0.25px
  headline-md:
    fontFamily: "Plus Jakarta Sans"
    fontSize: 20px
    fontWeight: 600
    lineHeight: 28px
    letterSpacing: 0px
  title-md:
    fontFamily: "Plus Jakarta Sans"
    fontSize: 16px
    fontWeight: 600
    lineHeight: 22px
    letterSpacing: 0px
  title-sm:
    fontFamily: "Plus Jakarta Sans"
    fontSize: 14px
    fontWeight: 600
    lineHeight: 20px
    letterSpacing: 0px
  body-lg:
    fontFamily: "Inter"
    fontSize: 15px
    fontWeight: 400
    lineHeight: 22px
    letterSpacing: 0px
  body-md:
    fontFamily: "Inter"
    fontSize: 14px
    fontWeight: 400
    lineHeight: 20px
    letterSpacing: 0px
  body-sm:
    fontFamily: "Inter"
    fontSize: 12px
    fontWeight: 400
    lineHeight: 18px
    letterSpacing: 0px
  label-lg:
    fontFamily: "Inter"
    fontSize: 14px
    fontWeight: 500
    lineHeight: 20px
    letterSpacing: 0px
  label-md:
    fontFamily: "Inter"
    fontSize: 12px
    fontWeight: 500
    lineHeight: 16px
    letterSpacing: 0.1px
  label-sm:
    fontFamily: "Inter"
    fontSize: 11px
    fontWeight: 500
    lineHeight: 14px
    letterSpacing: 0.2px
  mono-sm:
    fontFamily: "JetBrains Mono"
    fontSize: 11px
    fontWeight: 500
    lineHeight: 16px
    letterSpacing: 0px
```

## Layout & Spacing

As janelas principais seguem uma estrutura desktop nativa com barra de título do Windows 11 (ícone, título da janela e controles minimizar, maximizar, fechar), navegação lateral fixa de 240px na Central de Organização e grade fluida responsiva para os cartões de notas. Os widgets flutuantes mantêm largura compacta (entre 320px e 360px) com espaçamento interno em múltiplos de 4px e 8px.

```yaml
spacing:
  gutter-xs: 4px
  gutter-sm: 8px
  gutter-md: 12px
  gutter-lg: 16px
  gutter-xl: 24px
  section: 32px
  page-margin: 24px
```

## Elevation & Depth

A hierarquia visual segue o modelo Fluent do Windows 11: superfícies em camadas tonais combinadas com bordas sutis de 1px (`outline-variant`) e sombras ambientais discretas (`shadow-sm` para cartões na grade, `shadow-xl` para widgets flutuantes sobre a área de trabalho e painéis de personalização). Nunca utilizar bordas pesadas ou sombras dramáticas.

## Shapes

Todos os recipientes adotam cantos arredondados consistentes com o Windows 11: `12px` (`rounded-lg`) para janelas e widgets flutuantes, `8px` (`rounded`) para cartões internos, botões e campos de busca, e `4px` (`rounded-sm`) para caixas de seleção e teclas de atalho.

```yaml
rounded:
  sm: 4px
  DEFAULT: 8px
  md: 10px
  lg: 12px
  xl: 16px
  full: 9999px
```

## Motion & Micro-interaction

As transições são rápidas e funcionais: feedback imediato em botões e caixas de seleção (100ms), abertura suave de menus e painéis de personalização (180ms com desaceleração). Respeitar `prefers-reduced-motion` e animar apenas `transform`, `opacity` e cores.

```yaml
motion:
  state-change:
    duration: 100ms
    delay: 0ms
    timingFunction: ease-out
  surface-enter:
    duration: 180ms
    delay: 0ms
    timingFunction: cubic-bezier(0.2, 0, 0, 1)
  surface-exit:
    duration: 120ms
    delay: 0ms
    timingFunction: cubic-bezier(0.3, 0, 1, 1)
```

## Voice & Content Strategy

- **Tom de voz:** Direto, calmo e prático. Sem jargões técnicos nem entusiasmo artificial.
- **Capitalização:** Sentence case em botões, rótulos, abas e títulos de seção (ex.: "Nova nota", "Sempre no topo", "Salvamento automático").
- **Ações:** Verbos curtos no infinitivo ou substantivos claros de ação ("Fixar no topo", "Criar checklist", "Exportar backup").
- **Números e datas:** Formato brasileiro (`15/12/2026`, `14:30`) com `tabular-nums`.

## Components

Component implementations live as individual HTML sticker sheet files in
`components/`. Each file contains the canonical, styled HTML components with
`<!-- COMPONENT: name -->` comment markers. Read each file before use.

- **Button** → `@components/button.html` — `button-primary`, `button-icon`, `button-with-icon`
- **Card** → `@components/card.html` — `card-elevated`, `card-action`, `card-interactive`, `card-interactive-2`
- **Checkbox** → `@components/checkbox.html` — `checkbox-standard`, `checkbox-group`
- **Searchbar** → `@components/searchbar.html` — `searchbar-standard`, `searchbar-with-suggestions`
- **Toggle** → `@components/toggle.html` — `toggle-standard`, `toggle-label`, `toggle-description`
