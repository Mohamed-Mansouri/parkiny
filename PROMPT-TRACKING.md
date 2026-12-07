# Parkiny – Suivi des prompts

Claude enregistre et commite lui-même chaque prompt (pas de hook). Les règles exactes sont dans `CLAUDE.md`,
que Claude Code lit automatiquement au début de chaque session.

## Flux
```
idée brute ──► tools/enhance.py (optionnel) ──► prompt amélioré ──► Claude Code
                    │                                                │
                    └─ prompts/pending/<hash>.json                   ├─ début : crée prompts/records/P-NNNN.json
                                                                     └─ fin   : lignes modifiées + commit "Prompt-Id: P-NNNN"
```
- Le prompt amélioré doit être envoyé **tel quel** pour être relié au brut.
- Un prompt envoyé sans enhancer est quand même tracé (`enhanced: false`).
- Une réponse à une question de Claude (ex. `B` après `/speckit-clarify`) a son propre enregistrement,
  relié au prompt d'origine par `parent` (et la question posée dans `in_reply_to`).
  Dans `prompts/PROMPTS.md`, les réponses apparaissent sous ce prompt.
- Les modifications faites à la main entre deux prompts sont commitées à part (`Prompt-Id: MANUAL`) : jamais attribuées à Claude.
- Les commits utilisent votre identité git, sans ligne `Co-Authored-By`.

## Commandes
| But | Commande |
|---|---|
| Améliorer un prompt | `python tools/enhance.py "ma demande"` (nécessite la commande `claude`) |
| Générer le rendu pour le prof | `python tools/report.py` → `prompts/PROMPTS.md` |
| Quel prompt a écrit cette ligne ? | `bash tools/who-wrote.sh src/Fichier.cs 42` |
| Tous les commits d'un prompt | `git log --grep "Prompt-Id: P-0042"` |

## Fichiers produits (versionnés)
- `prompts/records/P-NNNN.json` : brut, envoyé, branche (= feature Spec Kit), fichiers + plages de lignes.
- `prompts/PROMPTS.md` : le journal lisible.

## Règles d'équipe
- Ne jamais réécrire l'historique (`rebase`, `squash`) sur les branches de feature : cela casse le lien ligne → prompt.
- Merge vers `main` en **merge commit** (pas squash).
