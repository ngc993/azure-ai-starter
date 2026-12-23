# Agent configuration

Open Admin and select an agent. The editor uses four tabs:

- General: name, description, mode and icon. The enabled switch remains visible in the header.
- Instructions & model: system instructions, model deployment and local greeting responses.
- Tools: the MCP switch and mode-specific functionality selection.
- Access: all users or specific Microsoft Entra security groups.

The header summarizes the current draft's model, MCP selection and access scope.
General editor navigation and actions use neutral design tokens; agent identity
and MCP functionality rows retain their Work/Personal accents.

All panels stay mounted while inactive panels are hidden. Switching tabs preserves
agent values, group-search state and MCP selections. Unsaved sections show a dot,
also announced in the tab's accessible name. Arrow keys move between tabs;
Home and End select the first and last tab. Opening an agent focuses its General
tab; returning to the list restores focus to that agent's card.

The shared sticky action bar saves all tabs together or discards the entire draft.
Required-field and configuration errors activate and focus the relevant panel;
the shared feedback area announces the reason. Validation is performed explicitly
before saving so hidden required controls do not block focus or submission.
Existing unsaved-change protection still applies when leaving the editor.

MCP permissions are stored and enforced server-side. See
`../../../../AI.Enterprise.Toolbox/README.md` for selection semantics.
Changing agent mode clears the MCP selection; disabling MCP retains it.

After explicit approval, regression tests cover keyboard/ARIA tab navigation,
persistent drafts and group-search state, saving and discarding all tabs together,
mode-specific MCP choices and validation routing. The component tests use jsdom
with lightweight Spectrum and Graph doubles; they do not call Microsoft Graph.
Run `npm test` and `npm run lint` from `AI.Enterprise.Web`. The full solution build
also compiles the frontend. Live browser visual checks were not performed.
