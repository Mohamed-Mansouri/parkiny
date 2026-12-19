# Parkiny Design

The look of every Parkiny page. The constitution (principle III) makes this file and the mockups next to
it binding: new pages follow them, and a change of style is made here first.

Implementation: MudBlazor with a `MudTheme` built from the values below
(`src/Parkiny.Client/Theme/ParkinyTheme.cs`); the same values are CSS variables `--pk-*` in
`src/Parkiny.Client/wwwroot/css/app.css` for custom styles.

## Colors

Dark theme only (v1.1, P-0198; softened in P-0199: slate instead of near-black, calmer teal, no glows): `MudThemeProvider IsDarkMode="true"`, `<html class="dark">`, one teal accent.

| Use | Value |
|---|---|
| Primary (buttons, links, focus, current menu entry, highlighted card) | `#3FBFAA` |
| Primary hover / pressed (a little darker) | `#34A793` |
| Text on primary | `#0D1F1C` |
| Primary light (current menu entry background, badges, avatar) | `#203A3A` (tint `rgba(63,191,170,.14)`) |
| Page background | `#171A1F` |
| Surface (cards, panels, menu, header) / raised surface 2 (inputs, hover) | `#1F2329` / `#272C33` |
| Border (hairline) / input border | `#363C45` (white 14 %) / `#737B89` (3:1) |
| Text: main / secondary / muted | `#E6E8EC` / `#B0B7C2` / `#9AA2AF` |
| Success / Error / Warning / Info | `#5BBF8F` / `#EB8F98` / `#D9B45E` / `#8DB4E6` |
| AI suggestions only: outline (dashed) and text / background | `#B1A3E8` / `#252338` |

Text keeps at least 4.5:1 against its background (WCAG AA; lowest pair 4.66:1, error text on a tinted raised surface); input borders 3:1; focus is a 2 px solid teal outline, never a glow. No text-shadow, no coloured box-shadow, no gradients on the hero, landing, welcome or call-to-action surfaces; shadows are neutral and soft. Status
colours are used as tinted badges with a dot, on translucent backgrounds. Lists (search results,
bookings, reviews) are one joined block with hairline dividers; vehicles and parkings stay separate cards.
The QR code, the scanner video and the white-label payment gateway pages keep their own light look on
purpose. Map tiles are darkened with a CSS filter; pins are teal (free) and grey (full).

AI suggestions (constitution IV) are always shown with the AI color and a dashed outline until a person
accepts them, so they are never mistaken for saved data.

## Fonts

From Google Fonts: **Ubuntu** 400 / 500 / 700 for headings, text, buttons and menu. Buttons are not
upper-cased. (Barlow was used before v1.1.)

## Shapes and sizes

- Radius: inputs and buttons 8–10 px (10 px used), cards 14–16 px (16 px used), panels 20 px.
- Touch targets (buttons, menu entries, toggles) at least 44 px high.
- Group titles (menu, home page): small upper-case text in the muted color, letter-spaced.

## Confirmations

- **Destructive actions use the `ConfirmDialog` component** (`src/Parkiny.Client/Layout/ConfirmDialog.razor`):
  suspending a user, deleting a vehicle, deleting a parking, unpublishing a parking (it hides the parking
  from all drivers, so it deserves a confirmation; confirmed by Med), regenerating a zone's spaces in the
  Parking Builder (the zone's spaces and their edits are replaced), deleting a builder zone that holds
  spaces ("Supprimer la zone A et ses 10 places ?"), and any later action that removes data or blocks someone. Always this component, never an ad-hoc message box.
  - Exception, the builder's single drawing edits (Med, 2026-12-09): deleting one space, aisle or
    entrance, or an empty zone, has no dialog; the builder's Undo (Ctrl+Z, top-bar button) brings it
    back instead.
  - Content: a title (a question, e.g. "Supprimer ce véhicule ?"), one sentence naming what is affected
    (e.g. the plate, or the user's name and email), a **red filled** button named after the action
    ("Supprimer", "Suspendre") on the right, and an outlined "Annuler" / "Cancel" on its left.
  - Look: dark surface dialog with a border, 20 px radius, title in the heading font, narrow (extra-small width, full width
    on phones).
  - Use: `await ConfirmDialog.ShowAsync(dialogs, title, message, confirmText)` → true only when the red
    button is chosen; cancel, Escape or a click outside → false and nothing happens. All texts come
    from the resource files.
  - Naming something (Med, P-0073): `ConfirmDialog.ShowNamedAsync(dialogs, title, message, name,
    confirmText)`, where title and message hold `{0}`. The name is shown in bold and without quotes,
    in the title (whose other words are then regular) and in the sentence.
- Non-destructive actions that still need a confirmation (e.g. adding a role to oneself on the profile)
  confirm inline, in the page, without a dialog.

## Layout

- **Page header (v1.1, P-0200)**: the side menu already shows where the user is, so the page `h1` (`.page-title`) is not shown on screen: it stays in the markup for screen readers and the document outline (same rules as `.visually-hidden`) and is shown again when printing. The short intro (`.page-intro`) comes first, small and muted, on one row with the page action (e.g. "Trouver une place", "Nouveau parking"), which sits at the end of the row; with no intro the action is alone on the right. Titles that are content, not menu labels, stay visible with `.page-title-keep`: the Driver home greeting, a parking's name (booking page, saved parking details, builder top bar, rates of a parking). Landing, Welcome, error pages and dialog titles keep their headings. The browser tab title (`PageTitle`) is unchanged.
- Signed-in users: from 1024 px a permanent side menu on the left; below 1024 px a top bar with a menu
  button that opens the same menu as a drawer (close button, dark backdrop; choosing an entry closes it).
- Side menu width: **272 px** (fixed, border included), so about 18 % of a 1536 px viewport; mockup 3
  measures about 248 px at that size. The drawer uses the same width, at most 85 % of the screen.
- Menu: groups **General** (Home, My profile), then one per role held, in the order **Driver**,
  **Parking Owner**, **Administration** (FR: Général, Conducteur, Propriétaire, Administration). Each
  entry once; the current page has the primary light background. Entries come from
  `Navigation.BuildMenu` (contracts/navigation.md); only existing pages are listed (no dead links): the
  task that builds a page adds its menu entry and home shortcut.
- Bottom of the side menu: language toggle, then the user (avatar with initials, name, roles) and a
  sign-out icon button. Bottom of the drawer: "Sign out" in the error color.
- Pages without the app frame (landing, welcome, suspended; also "access denied" and "not found" when not
  signed in): a simple white header with the logo and the language toggle, plus "Sign in" for visitors.
- Logo: a primary square with the first letter, then "Parkiny" in the heading font.

## Target screen

- Main target: a 15.6" 1080p laptop at 125 % scaling, i.e. a browser viewport of about **1536 × 730**.
  Desktop pages must look right at that size.
- The Parking Builder (M1) must fit in 100vh with no page scroll; its panels scroll inside if needed.
- Every page stays usable down to 360 px wide with no horizontal scroll (constitution III).

## Language

- The UI is in **French and English**. French is the default; a **FR | EN** toggle is in the top bar on
  small screens, at the bottom of the side menu on desktop, and in the simple header. The choice is saved
  in the browser (`localStorage`, only the value `fr` or `en`) and applied at startup; changing it
  reloads the page. Dates and numbers follow the chosen language.
- **All UI text comes from the resource files; no hard-coded strings in pages.** Resource files:
  `src/Parkiny.Client/Resources/UiText.resx` (French, default) and `UiText.en.resx` (English); a unit test
  checks that both have the same keys.
  - **Only allowed exception:** the error bar in `src/Parkiny.Client/wwwroot/index.html`
    (`#blazor-error-ui`). It can appear before the app and its resource files have loaded, so its text is
    hard-coded in both languages ("Une erreur est survenue. / An unhandled error has occurred."). No other
    hard-coded UI text is allowed.
- The API never sends UI text: it returns problem type codes (contracts/api.md) and the client shows the
  localized message for each code (`Problem_<code>` keys).
- Code, comments, specs and prompts stay in English.

## Mockups

### 1. Landing (`1-Landing.png`)

Simple header: logo on the left; "Se connecter" (outlined) and the language toggle on the right. Hero on
two columns (stacked below 1024 px): on the left a light primary badge "Stationnement intelligent", a
large heading ("Trouvez, réservez et payez votre place en quelques secondes."), a secondary-color lead,
the "Continuer avec Google" button (white, bordered, Google logo) and a small muted note ("Aucun mot de
passe à créer…"); on the right a white panel illustrating a parking level: title and address, a green
"12 places libres" badge, a grid of spaces A01–A24 in three states (free: green, occupied: grey,
reserved: primary) and their legend. Below, three white feature cards: Rechercher, Réserver, Payer. The
sign-in error message appears above the Google button.

### 2. Role choice (`2-welcome.png`)

Simple header with the logo only. One centred white panel: muted "Bienvenue, <name>", heading "Comment
allez-vous utiliser Parkiny ?", secondary text, then two selectable cards side by side (stacked on small
screens) with a checkbox, a title and a description: "Conducteur" and "Propriétaire de parking". A
chosen card has a primary border and a light primary background. Actions at the bottom right: "Se
déconnecter" (text) and "Continuer" (filled primary).

### 3. Home, desktop (`3-home-desktop.png`)

Side menu (white, right border): logo, groups GÉNÉRAL (Accueil, Mon profil), CONDUCTEUR, PROPRIÉTAIRE;
entries with a small square bullet; the current page on a light primary background with primary text.
At the bottom, separated by a line: avatar with initials, full name, roles ("Conducteur ·
Propriétaire") and a sign-out icon button. Content on the grey background: heading "Bonjour <first
name>", subtitle "Que voulez-vous faire aujourd'hui ?", then one upper-case section per role with
shortcut cards (title in the heading font, short description); the first card is filled primary.
Cards for features not built yet (e.g. statistics) are shown dashed and muted. The mockup also shows
entries of later modules (Trouver une place, Mes réservations, Parking Builder, Statistiques): they are
added by those modules, not before.

### 4. Home, mobile drawer (`4-home-mobile.png`)

360 px wide. Top bar: menu button, logo, avatar. The drawer covers most of the width over a dark
backdrop: "Parkiny" and a close button at the top, the same groups and entries as the side menu (no
bullets, larger rows), and "Se déconnecter" in the error color at the bottom.

### Pages without a mockup (profile, vehicles, users, denied, suspended, owner placeholder)

Same frame as mockup 3, narrow content column (`page-narrow`): page heading and subtitle, then white
panels (20 px radius). The profile has two panels: "Informations" (outlined fields: display name, phone
with an example of the international format, email read-only with a note; primary "Enregistrer" at the
bottom right, full width below 480 px) and "Mes rôles" (roles as light primary pills, a note that roles
can't be removed, then, for a user with only one of Driver / Parking Owner, a grey box offering the other
role with an outlined button and an inline confirmation). The vehicles page: heading with "Ajouter un
véhicule" (primary) on the right; with no vehicle, a panel saying so with the same button; otherwise one
white card per vehicle (plate in the heading font, type below, "Modifier" outlined and "Supprimer" in the
error color on the right; buttons share the width below 480 px). Adding or editing opens a panel above
the list (plate with a note that spaces and dashes are ignored, type as a select; "Annuler" and
"Enregistrer"); the card being edited gets a primary border; the plate example is Tunisian
("123 TU 4567 ou 123 تونس 4567"). "Supprimer" opens `ConfirmDialog` ("Confirmations"). The users page (wide content
column): search field with "Rechercher", the number of users, then a white table with 16 px radius
(upper-case muted column titles on a grey row: name, email, roles as light primary pills, status as a
pill — green dot "Actif" or light red "Suspendu" —, sign-up date in the chosen language, then "Rôles"
outlined and "Suspendre" in the error color or "Réactiver" in primary). The current admin's row has a
"vous" pill and no "Suspendre". "Rôles" opens a panel above the table with one checkbox card per role
(the admin's own Administrator box locked, with a note). "Suspendre" opens `ConfirmDialog`. Paging:
"Précédent", "Page x sur y", "Suivant" under the table. Below 768 px each row becomes a card with the
column name above each value and the buttons sharing the width. Success messages: light green box with
a green left border; errors (including refused actions such as the last administrator): light red box
in the error color; field errors under the field.

### 5. Parking Builder (`5-Builder.png`)

M1, desktop and tablet only. Fits in 100vh. Top bar: back button, parking name and "Brouillon ·
enregistré automatiquement", level tabs (Niveau -1, Niveau 0, +), "Aperçu conducteur" (outlined) and
"Publier le parking" (filled primary). "Aperçu conducteur" opens the parking's read-only view (the same
one phones get) at desktop size, so the Owner sees what drivers will see; it has no design of its own. Left panel "DESSINER": tools with keyboard letters (V Sélectionner,
P Place, Z Zone (remplissage auto), A Allée, E Entrée / sortie), then "ASSISTANT" with the AI action
"Détecter depuis une photo" in the AI colors. Centre: dotted canvas with zones of spaces (codes, PMR and
EV markers), an aisle with direction and a green "Entrée" marker; an AI suggestion is drawn with the
dashed AI outline and "Accepter" (filled AI color) / "Ignorer" buttons. Right panel "PLACE SÉLECTIONNÉE":
code, type (Standard / PMR / Électrique), "Hors service", then the auto-fill settings of the zone
(places, angle, "Régénérer les places"). Footer: counts (places, PMR, electric) and zoom.

**Added after the US3 review (Med, 2026-12-09):** Undo / Redo icon buttons (outlined, like the back
button) in the top bar after the parking name, also Ctrl+Z and Ctrl+Y / Ctrl+Shift+Z. The footer's zoom
has − / + and a text button "Ajuster" / "Fit"; the builder opens fitted, with the whole board visible
between the panels. Accessible spaces show the international wheelchair symbol in the primary color
instead of a "PMR" text marker, in both languages; the type is "PMR" in French and "Accessible" in
English. Electric spaces keep the green "EV" marker.

**Canvas navigation (Med, 2026-12-10, P-0069): the map convention.** The mouse wheel zooms around the
pointer within 25–200 %, like the app's map; a touchpad pinch zooms too, and the browser never zooms the
page over the canvas. To pan: drag the empty board (it shows a grab cursor with the select tool), Space +
drag with any tool, or drag with the middle button; Shift + wheel pans sideways. Browsers can't tell a
touchpad's two-finger scroll from a mouse wheel, so a vertical two-finger scroll zooms and a sideways
swipe pans sideways. The footer's zoom area has a tooltip summing this up ("Zoomer : molette (ou pincer
sur un pavé tactile). Se déplacer : faire glisser le fond du plan, Espace + glisser, clic molette +
glisser, ou Maj + molette pour aller sur les côtés."), and the select tool's hint says it too. Keyboard
shortcuts work while the canvas has focus.

**Publish and the read-only view (Med, 2026-12-11, P-0071).** "Publier le parking" saves what waits,
then either lists every missing item in the error banner under the top bar, or turns into the
primary-light "Publié" pill (same pill as "Mes parkings") followed by an outlined "Dépublier" (US8). The
read-only view (phones
below 768 px, and "Aperçu conducteur") is the builder without the side panels, Undo / Redo, "+" or the
level menu: the canvas takes the whole width, the level tabs only switch level, and the status line
reads "… · lecture seule". With a mouse it pans and zooms like the builder; on a touch screen one finger
drags and two fingers pinch (the zoom tooltip says so). On a phone the top bar wraps (tabs on their own
row) and a primary-light banner says "Lecture seule : pour modifier le plan, utilisez une tablette ou un
ordinateur." (wording confirmed by Med in French and English, P-0072). "Aperçu conducteur" opens on the
level being edited (confirmed by Med, P-0072), and in the preview the back button returns to the builder
on that level. From 768 to 1023 px the builder's level tabs go on their own row under the top bar.

**Unpublish and delete (US8, P-0072).** On the parking's details page, the heading row ends with
"Dépublier" (outlined) when the parking is published, or "Supprimer" (outlined, error color, bin icon)
when it is a draft; below 480 px they go under the title. Both open `ConfirmDialog` naming the parking
in bold, without quotes (Med, P-0073): title "Dépublier le parking **Parking Lac 2** ?" / "Unpublish
parking **Parking Lac 2**?", or "Supprimer le parking **Parking Lac 2** ?" / "Delete parking **Parking
Lac 2**?"; the sentence below names it in bold too. In such a title the words are regular and only the
name is bold. For a draft that was published before, the delete dialog says it is archived and kept for
past bookings and payments. "Supprimer" is on the details page only, not in the builder (Med, P-0073). After deleting,
the Owner is back on "Mes parkings"; after unpublishing, a success line says it is a draft again.

**AI assistant (feature 003, Med's checks P-0082–P-0087).** The left panel's "ASSISTANT" card:
- **No image**: "Détecter depuis une photo" (filled AI color, sparkle icon) opens the file picker (PNG or
  JPG, at most 10 MB), with two hint lines under it: what the image is for, and « Plan d'un niveau
  souterrain ou couvert : photographiez le plan d'évacuation ou exportez le plan en image (PNG/JPG). ».
  A refused file shows a red line naming the rule (size or type).
- **With an image**: a row of outlined buttons, "Ajuster l'image", "Masquer" / "Afficher", "Remplacer",
  "Supprimer l'image" (error color). The image sits behind the drawing at 50 % opacity and never takes
  the pointer. "Ajuster l'image" (pressed state) draws the image's outline with a move area, a corner
  scale handle and a rotate handle in the AI color; rotation is free, Shift snaps to 15°, and an "Angle
  (°)" field under the hint sets an exact value.
- **Detection**: above "Détecter" (filled AI color), the notice line is always visible, without a click:
  « Projet universitaire : l'image est envoyée à un service d'IA externe pour l'analyse. N'utilisez que
  des images de test. ». While it runs: « Analyse de l'image… », after 10 s the calm « Analyse en cours,
  cela peut prendre jusqu'à une minute… », with a text button "Annuler"; "Détecter" is disabled. A
  failure (unavailable, too long, already running) is a red line; none found or all already drawn is a
  grey line; each comes with a text button "Réessayer".
- **Suggestion layer**: dashed `#B1A3E8` outline and `#252338` fill above the drawing. A header bar
  above the canvas: sparkle icon, « Suggestion IA · N places détectées » (with « · M déjà dessinées »
  when some lie on drawn spaces), "Accepter" (filled AI color, all of them, one undo step) and
  "Ignorer" (outlined AI color).
- **One suggestion**: a click with the select tool selects it (solid outline, stronger fill) and shows
  the move/resize/rotate handles in the AI color, plus a small white bar next to its top-right corner
  with its own "Accepter" / "Ignorer", at a fixed screen size at any zoom. It rotates freely like the
  image (Shift snaps to 15°) and keeps its exact angle when accepted; spaces drawn by hand keep 15° steps.
- **Warning**: with suggestions waiting, switching level, a new detection, replacing or removing the
  image and leaving the builder open `ConfirmDialog`: « Suggestions non traitées » / « N suggestions non
  traitées seront perdues. », buttons "Rester" (cancel) and "Continuer" (confirm). Reloading or closing
  the tab gets the browser's own "leave this page?" prompt.

### 6. Bookings pages (M2, feature 004, no mockup)

Same frame and panels as the pages without a mockup; cards are white with the 16 px radius, and every
text is in `UiText` (FR + EN).
- **« Trouver une place »** (`/search`, Driver): the slot (start date and time, end time, end date moved to
  the next day when the end is earlier, with a note), the place (a click on the map or « Ma position »)
  and the radius (2, 5 or 10 km). Two columns from 900 px: the map (pins in primary, grey when
  « Complet ») and the list by distance, « Complet » last with a grey badge, at most 20. Below 900 px
  the map goes above the list. If the map can't load, a line says so and the list still works.
- **Booking page** (`/search/parkings/{id}`): the M1 read-only canvas with each space coloured free /
  taken / unavailable, an accessible list of the free spaces, « Choisir pour moi » and the « Place PMR »
  toggle, then a summary naming the space; a PMR space needs the permit box ticked.
- **« Mes réservations »** and the booking detail: one filtered list (since P-0207; no more groups à venir / en cours /
  passées) of booking cards with a status badge; the detail shows the QR code inline (220 px, white background) with the
  short code under it (« ABCDE-FGHJK ») and « Annuler » for an upcoming booking through `ConfirmDialog`
  naming the space in bold.
- **« Scanner »** (`/owner/scanner`, Parking Owner, narrow column): a « Caméra » panel with « Démarrer la
  caméra » (filled primary, QR icon); the video takes the panel's width once started. A « Code tapé »
  panel is always there (one field, upper case, « Rechercher »), camera or not. A refused or missing
  camera is a red line in the camera panel. The booking found shows as a card (times, status badge,
  level and space, plate in bold and the Driver's name, never email or phone); when check-in is open,
  « Marquer l'arrivée » (filled primary); otherwise a red line says why (trop tôt, terminée, déjà
  arrivé, annulée, compte suspendu). After check-in a green line « Arrivée enregistrée. » and, with the
  camera on, « Scanner un autre » (outlined).
- **« Réservations »** (`/owner/bookings`, Parking Owner): a filter panel (previous / next day icons
  around the date, « Aujourd'hui », the parking select « Tous mes parkings »), then one group per
  parking (name and count) of booking cards, by start time. Upcoming and current cards have « Marquer
  l'arrivée » (outlined primary); upcoming ones also « Annuler » (text, error color). « Annuler » opens
  the cancel dialog: the `ConfirmDialog` look (title naming the space in bold, the slot and the
  Driver's name, outlined « Retour », red « Annuler la réservation ») plus a required « Motif » (at most
  200 characters, told under the field; the Driver sees it). Below 480 px the card's buttons stack at
  full width. An empty day says « Aucune réservation ce jour-là. ».
- **Builder refusal** (FR-022a): turning a booked space « Hors service » shows in the builder's error
  banner « N réservation(s) à venir sur ces places : annulez-les d'abord depuis la vue du jour
  « Réservations ». » and one line per booking (space · slot).

**Search assistant (feature 007, P-0108, no mockup).** On « Trouver une place », above the form and map:
- **The box**: a panel with the AI dashed outline (`#B1A3E8`) and a light AI wash at the top, title
  « Décrivez votre recherche », a two-line field (300 characters, an example as placeholder), then
  « Dicter » (outlined AI color, mic icon; « Arrêter » with a mic-off icon and a pale AI fill while
  listening, `aria-pressed`) and « Analyser » (filled AI color, sparkle icon) on the right. Under them,
  in grey: the privacy line « La voix est transcrite par le service vocal de votre navigateur (Google ou
  Microsoft). » (only when the microphone is offered), then a polite status line (« Analyse… », the calm
  line after 5 s, « Formulaire rempli : vérifiez… ») and errors as the red line. Off on the server: the
  field is read-only (grey) with « L'assistant n'est pas activé sur ce serveur… », no microphone. No
  Web Speech API or a refused microphone: no « Dicter » (after a refusal, one grey line says why).
- **The form**: a field the assistant left empty shows « — » and a hint under the slot fields, with a
  3 px AI-colored left rule (« Précisez l'heure de fin. »); editing the field removes it. The place line
  names the matched parking (« Lieu : Parking Tunis City »). New row: « Place PMR » checkbox and
  « Véhicule » select (« Indifférent » first).
- **« Recommandé »**: the card gets a 2 px primary border, a filled primary badge after the name and one
  bold primary line under it (« Le plus proche (0,8 km) · 9 place(s) libre(s) · places PMR libres »).
  It is plain data, so it uses the primary color, not the AI color.
- Below 480 px the box's buttons take the full width, one per row.

### 7. Payment pages (M3, feature 005, no mockup)

Same frame, panels and cards as the bookings pages; every text is in `UiText` (FR + EN) and amounts are TND with 3
decimals (`Money`).
- **« Tarifs »** (`/mes-parkings/{id}/tarifs`, Parking Owner, reached by « Tarifs » on the parking page): a panel with one
  row per space type present in the parking (label, a TND field with « TND / h », « Non défini » as placeholder); a field
  outside 0,100–100,000 or with more than 3 decimals shows its red line under it. « Enregistrer » (filled primary) and a
  green saved line.
- **Payment page** (`/reservations/{id}/payer`, Driver): the parking, the slot, the amount in bold, the time left as a
  live countdown (« Il vous reste 12 min 30 s »), « Payer » (filled primary) and, after a refusal, a red line and
  « Réessayer le paiement ». When the hold is over the page says so and links to « Mes réservations ».
- **Simulator** (`/paiement/simulateur/{order}`, simulator only, narrow column): own layout (`GatewayLayout`, no app header or menu): a
  light grey page and a 400 px white panel with the Parkiny logo top left, « Numéro de la commande » (`REF…`) and the live hold
  countdown in bold. Step 1: card number with a card icon, « Mois » / « Année » drop-downs and « Code de sûreté » on one row,
  holder name, an optional e-mail (ticked checkbox), a small test note (« n'entrez aucune vraie carte »), then a full-width dark-blue
  « Paiement {montant} ». Step 2 « Code de confirmation »: same panel, one code field, « Valider » (same blue) and « Annuler » (link).
  Under the panel: padlock + « Paiement sécurisé » and three generic text marks. Square-ish inputs, thin grey borders (`.gw-*` in
  `app.css`). Nothing typed is kept or sent.
- **Receipt** (`/paiements/{id}/recu`): a bordered panel with the reference, date, parking and address, level and space, slot,
  plate and amount as a two-column list, a refund line when there is one, and « Imprimer ». Printing (A4) hides the menu, top
  bar, buttons and links: only the receipt is on the page, in black on white.
- **Status chips**: the same badge as bookings; « En attente de paiement » (amber) and « Expirée » (grey) on booking cards,
  « En cours » / « Réussi » / « Refusé » on « Mes paiements », and a line « Remboursement en cours » / « Remboursé » under
  the amount of a refunded booking or payment.
- **« Revenus »** (`/revenus`, Parking Owner): a filter panel (year, month with « Toute l'année », parking with « Tous les
  parkings »), then a table per parking (day or month, « Encaissé », « Remboursé », « Net », a total row). A table wider
  than the screen scrolls inside its panel; below 480 px the filters stack at full width.
- **« Remboursements en échec »** (`/admin/remboursements`, Administrator): one card per refund (reference and amount,
  the Driver's name, booking, date asked, number of tries and the last error code), oldest first.
- **Cancel dialog**: the `ConfirmDialog` look plus one line « Vous serez remboursé intégralement. » or « Aucun
  remboursement : l'annulation a lieu moins de 2 heures avant le début. ».

### 8. « Suggérer un prix » panel (M3, feature 008, no mockup)

A panel (`PriceSuggestions`, same frame and panel look as the rates form) under the form on « Tarifs »; every text is
in `UiText` (`Pricing_*`, FR + EN) and amounts are TND with 3 decimals. The AI color (`--pk-ai`, as on the 007
assistant box) marks what the AI wrote; everything else is the usual neutral palette.
- **Top**: title, a one-line intro, then « Suggérer un prix » (filled button with the sparkle icon). While it runs the label
  is « Analyse… » and the button is disabled; after 5 s a calm line says it takes a moment (the page stops waiting at
  20 s). Without any rate the button is disabled and a muted line (« Aucun type de place n'a de tarif… ») shows under it.
- **One row per space type** (a bordered card, 12 px radius; the AI's rows have a dashed `--pk-ai` border): the type
  name on the left and, on the right, the badge: « Proposé par l'IA » (`--pk-ai-light` fill, `--pk-ai` text and border)
  for an AI row, « Suggestion automatique (sans IA) » (page background, muted text, grey border) for a rule row. Under
  it a wrapping list of numbers: « Tarif actuel », « Tarif suggéré » (bold) and, for AI rows only, « Confiance »
  (Faible / Moyenne / Élevée). Then, when the answer was clamped, a muted line (« Limité à ±30 % » or « Limité à la
  plage autorisée »), and « Raison » with the AI's sentence or the rule's one (« Taux d'occupation de 85 % : … »).
- **Buttons of a row**: « Appliquer » (filled primary) and « Ignorer » (outlined); when the suggestion equals the
  current rate, « Tarif inchangé » replaces « Appliquer ». « Appliquer » opens the `ConfirmDialog` (« Appliquer ce
  tarif ? », type, old → new rate, confirm label « Appliquer »). A decision shows « Tarif appliqué. » / « Suggestion
  ignorée. » in the status line. A type without a rate shows the link « Définissez d'abord un tarif » to its field in
  the form.
- **Notes**: above the rows, one muted line says why the rows are automatic (AI off, busy, too slow, bad answer, fewer than 10
  bookings in 30 days); a red line (`role="alert"`) for an error. A last line reminds that nothing is applied until the
  Owner decides (« Rien n'est appliqué tant que vous n'avez pas décidé. »).
- **History**: « Historique des décisions », a table (date in Tunisia time, type, old, suggested, source « IA » /
  « Règles », decision « Appliquée » / « Ignorée »), newest first, at most 20, with an empty line when there is none.
- **360 px**: the rows stay one column; the head wraps so the badge goes under the name if needed, the numbers wrap, and
  « Appliquer » / « Ignorer » stack full width, one per line. Below 480 px the history table becomes stacked cards:
  the header row is hidden and each cell shows its column name (`data-label`) on the left and the value on the right.
  The dialog uses the standard `ConfirmDialog` width.

**Dropped from the mockup:** the "Tarif horaire (TND)" field of the right panel. Prices are owned by M3
(Paiement & Tarification) under the constitution's data ownership (principle I), so M1 shows and stores
no price. M3 will set base rates per parking and space type (002-parking-builder spec, clarification Q1).

### 9. Reviews and complaints (M4, feature 006, no mockup)

Pages and components of M4 use the same frame, cards and buttons as the other modules; every text is in `UiText`
(`Reviews_*`, `Claims_*`, `Moderation_*`, `Owner_*`, `Feedback_Error_*`, FR + EN) and a server problem is shown as the
text of its code, never as server text.
- **Stars** (`StarsView`): five stars, gold when filled and grey when empty, in one row that never wraps. In a form the
  stars are five buttons at least 44 px square (reachable with the keyboard; focus ring in the primary color). The average
  next to the stars shows one decimal and the count, e.g. « 4,3 (12 avis) »; without a visible review the line says
  « Pas encore d'avis ».
- **« Avis » section** (parking page): the summary (average, count and one bar per star 5 to 1), a star filter, then the
  review cards newest first and « Voir plus » (20 a page).
- **Review card**: the stars, the reviewer's first name and the initial of the last name (« Sami B. »), the date,
  « modifié » when edited, the comment; the Owner's reply underneath, indented, with « Réponse de … » and « modifié »
  when edited. A review hidden by the Administrator shows, on its author's page only, a red notice « Masqué par
  l'administrateur » with « Motif : … », the edit button is absent and « Supprimer » stays.
- **Forms**: the review form (stars required, comment up to 500 characters) and the complaint form (category list,
  description from 10 to 1000 characters) show a character counter under the field, a field error in red under the field,
  and a refusal from the server in a red line above the buttons (`role="alert"`). « Envoyer » is filled, « Annuler » outlined.
- **Complaint thread**: the head holds the parking, the booking's slot, the category and the status chip; a Payment
  complaint adds the line « Paiement : Payé / Remboursement en cours / Remboursé / Non payé / Information indisponible ».
  The messages come oldest first in one column, each with the author's name, a role label (« Conducteur », « Propriétaire »,
  « Administrateur ») and the date; the Owner's are light blue and the Administrator's light amber. A closed complaint
  replaces the message box with « Cette réclamation est clôturée ». Only the Administrator sees « Changer le statut » with
  one outlined button per allowed move (« Passer à : En cours »).
- **Status chips** (`claim-status`): a pill with the status text, never color alone: Ouverte (amber), En cours (blue), Résolue
  (green), Rejetée (red).
- **Moderation list**: cards like the review cards with a « Masqué » chip on hidden ones; « Masquer » (red outline) or
  « Rétablir » (primary outline) and « Historique » (text button) that opens the hide and restore lines, oldest first, under
  the card. A filter « Visibles / Masqués / Tous les avis » sits above the list.
- **Hide dialog**: the standard confirmation look (`ConfirmDialog` width and spacing): title « Masquer cet avis ? », one
  sentence naming the author, the reason box with its counter (5 to 300 characters), a red « Masquer » and « Annuler ».
  A reason that is too short or too long stays in the dialog with the red line « Le motif doit faire entre 5 et 300
  caractères ».
- **« Mes réservations »**: « Signaler un problème » (outlined) on every booking card, in the same row as the review
  button, and « Voir ma réclamation » in its place while a complaint of that booking is open. The complaint form opens
  under the card.
- **360 px**: the cards, the thread and the filters are one column; the action buttons of a card stack at full width
  (≤ 480 px); the stars row and the status chip never wrap inside; no horizontal scroll.

> Layout rule (v1.1): `.card.result-card` (search results, bookings, payments) is a wrapping row sized by its content (`flex-direction: row`, `height: auto`, `min-height: 0`); it must not keep `.card`'s column, or the 260 px flex-basis of its first child becomes a height.

> Compact sizes (v1.1, for a 15.6" laptop, about 1536 × 730): page `h1` `clamp(1.4rem, 2.2vw, 1.75rem)` (was up to 2.75rem), intro 0.95 rem, panel heading 1.15 rem (`.panel-title`, now only in `app.css`), panel and card padding about 1 × 1.25 rem (was 1.5 to 2.5 rem), list and card gaps 0.5 to 0.75 rem, page padding top `clamp(0.75rem, 1.6vw, 1.25rem)`, fields `Margin.Dense`, `--pk-touch` 40 px (44 px again at 480 px and below), MudBlazor heading sizes 1 to 1.75 rem, body text unchanged. Pages must not set their own sizes for these.

### 10. « Analyser les avis » panel and the AI flags (M4, feature 009, no mockup)

New texts are in `UiText` (`ReviewAi_*`, FR + EN). The AI color (`--pk-ai`, as on the 007 and 008 panels) marks what the AI wrote or
flagged; the automatic analysis uses the neutral badge. Colors are never the only signal: every share, chip and badge also has its text.
- **Panel** (`ReviewAnalysisPanel`, on « Avis & réclamations », under the parking picker, same panel frame): title, a one-line intro, then
  « Analyser les avis » (filled, sparkle icon). While it runs the label is « Analyse… » and the button is disabled; after 5 s a calm line says
  it takes a moment (the page stops waiting at 20 s). With fewer than 5 commented reviews the button is disabled and the line « 4 avis avec
  commentaire, 5 minimum » shows. A stored analysis shows at once; « Réanalyser » replaces the button only when the server offers it.
- **Result**: badge « Proposé par l'IA » (`--pk-ai-light` fill) or « Analyse automatique (sans IA) » (page background, grey border), « Basé sur
  N avis », the date in Tunisia time, then at most one muted note (AI off, busy, too slow, bad answer), « N nouveaux avis depuis l'analyse »
  and « Des avis ont été modifiés ». When a failed « Réanalyser » replaced an AI analysis, a note says so. The AI summary (3 to 4
  sentences) and the suggestions follow the page language without a new call; an automatic analysis has no summary and says so.
- **Shares**: three rows (Positifs, Neutres, Négatifs), each a label, a bar and the percentage; they add up to 100. **Themes**: a list
  « Propreté : 4 avis, plutôt négatif ».
- **Chips** (`ReviewChips`) under each analysed review of the Owner's list: the sentiment, then 1 to 3 themes; a review without a current tag has
  none. Two filters (theme, sentiment) above the list work alone and together; no match shows « Aucun avis ne correspond à ces filtres ».
- **Administrator** (« Modération des avis »): the badge « Signalé par l'IA » next to the stars, the code and the AI's reason in the page
  language under the comment, the checkbox « Signalés par l'IA », and one calm line when a listed review's parking has no AI analysis.
  Hiding keeps the same dialog; the flag never hides anything by itself.
- **360 px**: the panel, the share rows and the filters are one column; chips and the head wrap; « Analyser les avis » is full width
  (≤ 480 px); no horizontal scroll.

### 11. Home page « Accueil » (v1.1, no mockup)

Inspired by a landing-page reference (structure only: the theme stays light with the blue accent). All sizes follow the v1.1 compact rules above.
- **Driver**: a hero panel (« Bonjour <prénom> » as the usual compact page title, one sentence, then one row of date, start, end and « Rechercher »)
  that opens `/search?startDate&start&endDate&end&radiusKm=5`, exactly the URL the search page writes (the search page has no place or name
  field: the place is chosen there); the end must be after the start, as on the search page. Under it, a strip with the current booking, else the next
  upcoming one (badge, parking name, slot, « Voir la réservation »), absent when there is none or the bookings can't be read. Then « Comment ça marche »
  (3 step cards with an icon) and « Ce que Parkiny vous apporte » (availability for the slot, clear prices and refund, reviews and ratings, and the
  search assistant card only when the assistant is on). Nothing invented: no figures, testimonials or FAQ. The assistant box itself stays on the
  search page.
- **Shortcuts**: below, a compact row of small link cards per role held (Driver, Owner, Administration) then General, same links as the menu. A user
  without the Driver role sees only the greeting, the intro and that row.
- **1536 × 730**: hero, strip and the first row of step cards are in the first screen. **360 px (≤ 480)**: the search fields stack, « Rechercher » and
  the strip link are full width and 44 px high, the cards are one column.

### 12. « Trouver une place » layout and the Cards / Grid toggle (v1.1, P-0201, Med's "option B")

On a 15.6 inch screen (about 1536x730 visible) the results must be visible without scrolling.

- **Page**: `page page-wide` (container up to 1400 px; other pages keep their width).
- **Assistant** (`AssistantBox`): a slim bar, collapsed by default: AI icon, title "Décrivez votre recherche", an
  expand button (`#assist-toggle`, `aria-expanded`). Open: the sentence field, "Dicter" and "Analyser" on one row;
  the voice-privacy sentence stays as small muted text. All its elements stay in the page (hidden while collapsed).
- **Filter bar** (`.filter-bar`, one panel): date, start, end, end date, radius, "Ma position", PMR box, vehicle
  and "Rechercher" on one wrapping row (two rows at 1536 px). It is open without search parameters; after a
  successful search it folds into one line ("sam. 19 déc. 11:15 – 13:15 · 5 km · Tout véhicule") with an
  "Modifier" / "Edit" button (`#filter-edit`); applying an assistant suggestion opens it again. The form's fields stay in
  the page when it is folded. The "no place chosen" line is one small muted line.
- **Results and map**: the list on the left (about 55 %), the map on the right (about 45 %), sticky (full height of
  the screen, between 22 and 48 rem), so it stays while the list scrolls. A "Masquer la carte" button
  (`#map-toggle`, `aria-pressed`) collapses the map and the list takes the full width; Leaflet measures the map again
  when it is shown. Before the first search the map is alone, full width.
- **Below 900 px**: filter bar, then the map button, the map (16 rem high) above the results; everything stacks,
  no horizontal scroll at 360 px, touch targets 44 px.

**Cards / Grid toggle** (`Layout/ViewToggle.razor`, shared): two buttons "Cartes" / "Grille" (icon + label,
`aria-pressed`) at the right of a list heading (`.list-head`). The choice is kept per list in `localStorage`
(`parkiny.view.<key>`, default Cards) and applied after the first render. Used by the search results (`search`) and
by "Mes réservations" (one switch in the filter bar, key `bookings-group-past`, the old « past » group's key so the choice
stays); other lists can adopt it later.

**The data grid** (P-0202, replaces the first version of P-0201, rejected by Med): one table style for every list
that has the toggle (`.grid-wrap` > `table.data-grid` in `app.css`).

- It stretches to the full width of the page (the pages with a grid use `page-wide`, up to 1400 px) and has **no scroll
  box of its own**: no `overflow` or `max-height` on the wrapper, no horizontal scrollbar; the page scrolls. The header is
  sticky relative to the page from 1025 px.
- Column rules: short columns (date and time, space, status, payment, price, rating) carry `.nw` (never wrap); text
  columns (parking name and address, comment, driver) carry `.main` and take the rest, wrapping if needed. Related
  pieces share one cell ("Rez-de-chaussée / P259", with the plate or address as a small muted second line, `.grid-sub`).
  Actions are in the last column, one row, small buttons (`.grid-actions`), never wrapped under each other.
- Below 900 px the same markup is shown as stacked cards (a row is a card, each cell shows its `data-label`); the toggle
  is hidden there. A review or complaint form opens in a full-width row under the row (`tr.grid-form`).
- Search results: in Grid the list takes the full width and the map goes under it (Cards keep list and map side by side).

Search grid (`#result-grid`): Parking (name + badges "Recommandé" and free places), Raison ou adresse (+ distance), Note,
Prix, Horaires, "Voir les places". Bookings grid (`.bookings-grid`): Parking, Date et heure, Place, Statut, Paiement, Prix,
Actions (details / QR / pay, leave or edit a review, report or view a complaint).

**Pages with the toggle** (key in `localStorage` `parkiny.view.<key>`, default Cards): search results (`search`), My
bookings (`bookings-group-past`, one list), My payments (`payments`), My reviews (`reviews-mine`), My
complaints (`complaints-mine`), My parkings (`parkings`), Owner day view (`owner-day`), Owner reviews and complaints
(`owner-reviews`, `owner-complaints`), Admin review moderation (`admin-moderation`), Admin complaints
(`admin-complaints`), Failed refunds (`failed-refunds`).

**Pages without it, on purpose**: My vehicles (two data columns, plate and type, a card is already one line), Users and
Earnings (already real tables), the 009 analysis panel (chips and short summaries, not rows), the Scanner and every
detail or form page.

### 13. List header and filter bar (v1.1, P-0203)

**List header** (`.list-head`): the group heading sits on the LEFT, directly followed by its content (small gap below);
only the Cards/Grid toggle is pushed to the right (`.list-head > .view-toggle:only-child`). A heading with no toggle
(an empty group) is never pushed right. The page's intro text and its main action ("Trouver une place") are one toolbar
row (`.bookings-head`: intro left, button right).

**Filter bar** (`ListFilterBar` + `ListFilterModel` in `Layout/`, used on My bookings only for now): a compact dark panel
above the list, one row at 1536 px, wrapping below, one column at 480 px; every control 40/44 px high.
- Controls: free text (parking, address, space, level, plate; case and accent insensitive, every word must match),
  multi-selects as `<details>` with checkboxes (Statut = the 8 booking statuses, Paiement = Payé / Remboursement en
  cours / Remboursé / Non payé), a Parking select (parkings present in the bookings), Du / Au dates (on the start day,
  Tunis time) and a sort select with an ascending/descending button.
- Below: result count "7 sur 10 réservations" (`role=status`, `aria-live=polite`), "Effacer tous les filtres" (disabled
  when no filter is active) and the active filters as chips (buttons; × removes only that filter). **P-0207**: the
  Cards/Grid switch sits at the right end of this count row (`ListFilterBar` `Extra` slot, `.filter-extra`).
- **One list (P-0207)**: the three group sections (À venir / En cours / Passées, their counts and "Aucune." lines) are gone
  from /bookings; Med: "there is already a filter". All the Driver's bookings are in one list, in Cards or Grid, with no
  headings between rows; the status badge of each row shows its phase and the Statut filter and the date range cover what
  the groups gave. A list with no match says "Aucune réservation ne correspond à vos filtres."; a Driver with no booking
  sees the plain empty state with « Trouver une place ». Over 25 rows it shows 25 and "Afficher plus" (one button).
  Filters apply to both views.
- URL: `q`, `status`, `pay` (comma lists), `parking`, `from`, `to`, `sort` (`date|price|status|parking`), `dir`
  (`desc`); read on load and on every navigation, invalid values ignored; typing replaces the history entry, other
  changes add one. The Cards/Grid choice stays in localStorage.
- Sort: default is date and time, newest first (upcoming and current bookings come before the past ones); grid headers Parking, Date et
  heure, Statut and Prix are buttons (`aria-sort`, ↑ ↓ ↕) and the same sort applies to Cards.

### 14. « ? » help on the AI features (v1.1, P-0204)

Every AI feature has an `AiHelpButton` (`Layout/`): a 28 px round outlined « ? » (36 px at ≤ 480 px) in the teal accent,
placed right after the feature's title or beside its main control. It is a real `<button type="button">` (Tab, Enter, Space),
`aria-label` and tooltip « Comment ça marche ? » / "How does this work?", `aria-haspopup="dialog"`. It opens `AiHelpDialog`
(MudDialog, small width, title = the feature name, scrollable body up to 70 vh, « Fermer » / "Close", Escape and outside
click close it, focus stays inside while it is open).

| Feature (`AiHelp` key) | Where the « ? » is |
|---|---|
| `builder-detect` | Builder, Assistant panel title, and the suggestion bar « Suggestion IA » (next to Accepter / Ignorer) |
| `search-assistant` | « Décrivez votre recherche » bar on /search, next to its title |
| `price-suggestion` | « Suggérer un prix » panel title (Tarifs) |
| `review-analysis` | « Analyser les avis » panel title (Owner) |
| `review-flags` | Administrator moderation, next to the « Signalé par l'IA » filter |

**Content**: one fixed HTML fragment per feature and language, `src/Parkiny.Client/Help/Ai/<feature>.<fr|en>.html`, embedded in
the client assembly (`WithCulture="false"`, or `.en.html` is taken for a satellite resource) and read by `AiHelp.Template`
(cached). It is trusted static content shown as markup; nothing from a user ever reaches it. **The content is technical (P-0205):
it explains how Claude is called by Parkiny, for a developer or a jury, not how the feature feels to an end user.** Nine `<h3>`
sections in this order: 1 where it runs (classes, endpoint, client call, config switch such as `Assistant:Provider`), 2 the exact call (the real `claude -p`
command line and arguments: `--tools ""`, `--output-format json`, `--max-turns 3`, `--strict-mcp-config`, `--setting-sources project`,
`--no-session-persistence`; no `--model`, no API key; stdin or `@image.jpg` argument; empty temp folder; timeout; process-tree
kill; concurrency), 3 the prompt (real wording trimmed, placeholders, JSON schema, anti-injection), 4 what is sent / not sent,
5 after Claude answers (strict parsing, validation, server-computed numbers), 6 limits and protection, 7 fallback (the class
that replaces the AI and how the UI shows it), 8 a sequence table; then « Source files ». Tables and `<pre><code>` blocks,
about 300–500 words of prose plus code, FR and EN with the same code blocks. `review-flags` has no call of its own: flags are
part of the Owner's analysis and hiding or restoring a review deletes its tag. Styles: the `ai-help` block at the end of
`app.css` (headings, lists, tables, dark `pre` that scrolls inside the block only), dark theme and 360 px readable.
`AiHelpTests` checks both languages, the code block, the tables, the « Source files » section, the real command and the absence of
any address or key.

**Adding an AI feature**: write both files, add the key to `AiHelp.Features`, add `AiHelp_Title_<key>` in both resx files, place
`<AiHelpButton Feature="…" />`. `AiHelpTests` fails when a file, a title or a language is missing, or a file has no feature.

**Not AI, so no « ? »**: « Choisir pour moi » on the booking page (a fixed order: level, then code), the automatic rule-based
suggestions and analyses (they are the fallback, explained inside the AI dialogs).
