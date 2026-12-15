# Análise do Protótipo Stitch — MemoDesk

> Referência oficial: `stitch_memodesk_floating_notes/memodesk_design_system.md` e os 14 arquivos `code.html` (7 pares claro/escuro).  
> Regra: Os arquivos originais do Stitch em `stitch_memodesk_floating_notes/` são preservados intactos como referência de design e não são usados como WebView. A implementação é 100% nativa em WPF/XAML.

---

## 1. Inventário das Telas do Protótipo

| # | Tela (Claro) | Tela (Escuro) | Papel na Aplicação WPF |
|---|---|---|---|
| 1 | `central_de_organiza_o` | `central_de_organiza_o_tema_escuro` | `MainWindow` — Central de Organização (shell principal com sidebar 240px, KPIs, busca, filtros, grade/lista de cards). |
| 2 | `rea_de_trabalho_widgets_flutuantes` | `rea_de_trabalho_tema_escuro` | Comportamento da área de trabalho do Windows com múltiplos `FloatingWidgetWindow` independentes ativos simultaneamente. |
| 3 | `widget_de_nota_em_edi_o` | `widget_de_nota_em_edi_o_tema_escuro` | `FloatingWidgetWindow` (modo Nota) — título editável, pin, minimizar, menu `...`, fechar, barra de formatação rápida, imagens, anexos e seletor rápido de cor. |
| 4 | `widget_de_checklist` | `widget_de_checklist_tema_escuro` | `FloatingWidgetWindow` (modo Checklist) — header colorido, prazo, barra de progresso (`X de Y (Z%)`), reordenação (`drag_indicator`), checkboxes, exclusão e adição rápida de item. |
| 5 | `editor_completo` | `editor_completo_tema_escuro` | `FullEditorView` (ou janela/aba dedicada aberta a partir da Central ou widget) — toolbar completa (fonte, tamanho, B/I/U, cor do texto, listas, checklist integrado, imagem, anexo, cor de fundo) + indicador de salvamento automático. |
| 6 | `painel_de_personaliza_o` | `painel_de_personaliza_o_tema_escuro` | `CustomizationPanelWindow` / Popup — cor de fundo/destaque (5 predefinidas + picker custom), cor do texto, fonte, tamanho, opacidade (40–100%), dimensões (Compacto/Médio/Largo), toggles (Sempre no topo, Visível na área de trabalho, Recolher ao perder foco). |
| 7 | `configura_es` | `configura_es_tema_escuro` | `SettingsView` na Central — Aparência (Claro/Escuro/Sistema), Inicialização com Windows, Notificações de prazos, Atalhos globais configuráveis, Pasta de dados, Backup e Restauração, Compartilhamento e Atualizações. |

---

## 2. Sistema Visual (MemoDesk Fluent)

### 2.1 Paleta de Cores
- **Brand / Primary (Graphite Indigo)**:
  - Claro: `Primary #1F108E`, `PrimaryContainer #3730A3`, `OnPrimary #FFFFFF`, `Secondary #5B5A86`, `SecondaryContainer #CDCAFD`.
  - Escuro: `Primary #C3C0FF`, `OnPrimary #231691`, `PrimaryContainer #3730A3`, `Secondary #C4C1F5`, `SecondaryContainer #43426D`.
- **Superfícies em Camadas (Mica-inspired)**:
  - Claro: `Background #F4F5F7`, `Surface #F8F9FB`, `SurfaceContainerLowest #FFFFFF`, `SurfaceContainerLow #F2F3F7`, `SurfaceContainer #EAECEF`, `SurfaceContainerHigh #E2E4E9`, `SurfaceContainerHighest #D9DCE3`, `OnSurface #1B1B22`, `OnSurfaceVariant #464553`, `Outline #777584`, `OutlineVariant #D0D3DC`.
  - Escuro: `Background #131418`, `Surface #18191E`, `SurfaceContainerLowest #0E0F13`, `SurfaceContainerLow #1D1E24`, `SurfaceContainer #23252C`, `SurfaceContainerHigh #2C2E36`, `SurfaceContainerHighest #363842`, `OnSurface #E4E1EB`, `OnSurfaceVariant #C8C4D5`, `Outline #918F9E`, `OutlineVariant #383A44`.
- **Cores de Notas (5 predefinidas + custom)**:
  - Amarelo: Fundo `#FEF9C3`, Header `#FEF08A`, Texto `#422006`
  - Azul: Fundo `#E0F2FE`, Header `#BAE6FD`, Texto `#0C4A6E`
  - Verde: Fundo `#DCFCE7`, Header `#BBF7D0`, Texto `#14532D`
  - Rosa: Fundo `#FCE7F3`, Header `#FBCFE8`, Texto `#500724`
  - Personalizado (Violeta padrão): Fundo `#EDE9FE`, Header `#DDD6FE`, Texto `#2E1065`
  - **Estratégia Tema Escuro**: No tema escuro, os cards e widgets usam corpo escuro (`#23252C`) com texto claro (`#E4E1EB`), preservando a cor pastel **no cabeçalho** (`note-*-header` com texto escuro de alto contraste) para identificação imediata sem ofuscamento noturno.
- **Status**:
  - Claro: `Success #15803D` / `SuccessContainer #DCFCE7` / `OnSuccessContainer #14532D`; `Warning #B45309` / `WarningContainer #FEF3C7` / `OnWarningContainer #451A03`; `Error #BA1A1A` / `ErrorContainer #FFDAD6`.
  - Escuro (ajuste de contraste para corrigir inconsistência do protótipo): `Success #4ADE80` / `SuccessContainer #14532D` / `OnSuccessContainer #DCFCE7`; `Warning #FBBF24` / `WarningContainer #451A03` / `OnWarningContainer #FEF3C7`; `Error #FFB4AB` / `ErrorContainer #93000A`.

### 2.2 Tipografia e Espaçamento
- **Fontes**: `Plus Jakarta Sans` (títulos/cabeçalhos), `Inter` (corpo/controles), `JetBrains Mono` (atalhos, contadores e datas com `tabular-nums`), com fallback seguro para `Segoe UI` / `Consolas` caso a fonte TTF não esteja instalada no sistema.
- **Escala**: `display-md` (36px), `headline-lg` (24px), `headline-md` (20px), `title-md` (16px), `title-sm` (14px), `body-lg` (15px), `body-md` (14px), `body-sm` (12px), `label-lg` (14px), `label-md` (12px), `label-sm` (11px), `mono-sm` (11px).
- **Raios de borda**: `4px` (checkboxes/kbd), `8px` (botões/inputs/cards internos), `12px` (janelas e widgets flutuantes).
- **Layout**: Titlebar de `44px`, Sidebar fixa de `240px`, margens de página `24px`, espaçamentos em múltiplos de `4px` e `8px`, largura padrão de widgets `320px–360px` (padrão Médio: `340 × 380 px`).

---

## 3. Inconsistências Identificadas no Protótipo e Resoluções

| # | Inconsistência no Stitch | Resolução na Implementação WPF |
|---|---|---|
| 1 | `memodesk_design_system.md` não documentava o padrão de corpo escuro + header pastel dos HTMLs escuros. | Adotar explicitamente o padrão do protótipo: corpo pastel no tema claro e corpo `#23252C` + header pastel no tema escuro (com opção de cor customizada). |
| 2 | `success-container` e `warning-container` claros demais sobre o fundo escuro em badges (`Salvamento automático ativo`, `Ativo`, `Pendente`). | Criar variantes `SuccessContainerBrush` e `WarningContainerBrush` específicas para `DarkTheme.xaml` com fundo escuro e texto claro. |
| 3 | Botão `more_horiz` presente em todos os widgets, mas sem markup de menu de contexto nos HTMLs. | Implementar `ContextMenu` nativo estilizado em Fluent Design com: *Personalizar*, *Abrir no editor completo*, *Abrir na Central*, *Compartilhar na rede local*, *Duplicar*, *Arquivar*, *Excluir*. |
| 4 | Titlebar com `48px` no Editor Completo vs `44px` na Central e Configurações. | Padronizar todas as janelas principais com barra de título de `44px` (`FluentTitleBar`). |
| 5 | Sidebar de Configurações omitia *Favoritos*, *Arquivadas* e *Categorias*. | Manter a mesma sidebar completa da Central em todas as visões (incluindo *Configurações* e *Compartilhadas*). |
| 6 | Seletor rápido de cor em `widget_de_nota_em_edi_o` e `editor_completo` tinha 4 cores (omitindo `note-custom`). | Incluir as 5 cores padrão (Amarelo, Azul, Verde, Rosa, Violeta) + botão de cor personalizada em todos os seletores. |
| 7 | Widget de Checklist omitia botões *Minimizar* e *Fechar* no header. | Padronizar o header de todos os widgets (`FloatingWidgetWindow`) com: *Fixar no topo*, *Recolher/Expandir*, *Minimizar*, *Menu (`...`)* e *Fechar*. |
| 8 | Bug de classe `translate-x-4.5` nos toggles do Painel de Personalização. | Usar `ToggleButton` WPF customizado (`FluentToggleSwitchStyle`) com animação suave de `100ms` para todos os switches. |
| 9 | Links `href` fictícios entre telas HTML. | Substituir por navegação MVVM real via `INavigationService` e `IWidgetManagerService`. |

---

## 4. Mapeamento Tela Stitch → Funcionalidades do Produto

- **Central de Organização**:
  - Navegação lateral: *Visão geral*, *Todas as notas*, *Minhas tarefas*, *Checklists*, *Favoritos*, *Arquivadas*, *Compartilhadas*, *Categorias* (dinâmicas com cor e contagem), *Configurações*.
  - Busca instantânea (`Ctrl+K`) por título, conteúdo e tags; filtros por Categoria, Tipo, Situação; ordenação por criação/atualização; alternância Grade/Lista.
  - KPIs em tempo real direto do SQLite: *Tarefas pendentes*, *Tarefas concluídas*, *Widgets na área de trabalho*.
  - Ações rápidas: *Nova nota*, *Criar checklist*, *Criar tarefa*.
- **Editor Completo**:
  - Edição rica (`RichTextBox` com `FlowDocument` serializado em XAML/JSON estruturado): Negrito, Itálico, Sublinhado, Destaque, Cor do texto, Fonte, Tamanho, Listas com marcadores/numeradas, Imagens embutidas, Anexos de arquivo e Checklist integrado.
  - Salvamento automático com debounce (600ms) e indicador de estado (`Salvando...` / `Salvo`).
- **Widgets Flutuantes**:
  - Janelas WPF independentes (`ShowInTaskbar="False"` ou configurável, `AllowsTransparency="True"`, `WindowStyle="None"`), arrastáveis pela barra superior, redimensionáveis pelas bordas, Sempre no Topo (`Topmost`), Recolher (modo compacto mostrando apenas o header), Opacidade configurável (40%–100%), persistência automática de posição/tamanho com validação multi-monitor e DPI.
- **Painel de Personalização**:
  - Aplicado em tempo real ao widget/nota selecionada e persistido no banco.
- **Configurações**:
  - Tema (Claro, Escuro, Sistema), Inicialização com Windows (Registry Run key), Minimizar para bandeja, Atalhos globais, Backup/Restauração manual e automática, Rede Local (porta, IP local, gerenciamento de compartilhamentos) e Atualizações (verificação manual/automática no GitHub Releases).
