## Codebase navigation

Start with docs/codebase-map/INDEX.md when present; read relevant sections and verify referenced paths.

## UI: single animated field border

- All interface fields must have exactly one visible perimeter in normal, focused, selected and expanded states.
- Animate the existing border to indicate focus; never add a second outline, ring, box-shadow or nested wrapper border.
- If a wrapper draws the border (for example, a search control), its inner input must remain borderless and have no outline or shadow.
- Expanded custom selects use their existing animated perimeter only; do not combine it with a focus outline.
- Keep keyboard focus visible and respect prefers-reduced-motion, using a static accent border when motion is reduced.
