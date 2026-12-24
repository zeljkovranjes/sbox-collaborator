# Changelog

## 2026-12-24
### Security
- Links from the server or teammates only open when they are web addresses. Before, a crafted link
  could start a program or open a network share.
- The copied `git switch` command is only offered when the branch name is safe to paste into a
  terminal. Before, a teammate could put shell commands in a task's branch name.
- Messages, tasks, commits and names are shown as plain text. Before, HTML in them was rendered,
  including images loaded from other machines and disguised links.
- macOS and Linux: signing out and in again uses the new access key. Before, the previous key was
  sent until the editor restarted, even to a different server.
- The access key is no longer saved unencrypted when encryption isn't available; it is kept until the
  editor closes. Changing the server address removes the saved key.
- Requests no longer follow redirects, so a server key can't be passed on to another address.
### Breaking
- Plain `http://` to a public IP address is refused, because the access key could be read on the way.
  Use `https://`. Localhost and private network addresses still work over `http://`.

## 2026-10-06
### Breaking
- Editor code moved to namespaces under `Collaborator.EditorTools`. Only matters if your own editor
  code calls into this library; update its `using` lines:
  - `Collaborator.Net` -> `Collaborator.EditorTools.Net` (`CollabClient`, `CollabException`,
    `CollabJson`, `EventStream` and all server models such as `TaskItem`, `Reservation`, `TeamMessage`)
  - `Collaborator` -> `Collaborator.EditorTools.Session` (`CollabSession`, `ConnectionState`,
    `AssetGuard`, `AssetSync`, `EditorAutomation`, `EditorThread`, `ProjectPaths`, `SecureStore`,
    `Settings`)
  - `Collaborator.Toasts` -> `Collaborator.EditorTools.UI.Toasts`
  - `Collaborator.UI` -> `Collaborator.EditorTools.UI` (`CollaboratorWindow`, `CollaboratorView`,
    `ProjectPickerView`, `MainView`, `SignInView`, `HandoffDialog`, `HistoryWindow`, `Rows`,
    `Browser`, `UiStyle`)
  - `Collaborator.UI` -> `Collaborator.EditorTools.UI.Pages` (`Page`, `HomePage`, `TasksPage`,
    `FilesPage`, `MessagesPage`, `ActivityPage`, `TestsPage`, `SettingsPage`)
  - `Collaborator.UI` -> `Collaborator.EditorTools.UI.Widgets` (`Card`, `StatusDot`, `SectionHeader`,
    `SectionCaption`, `IconLabel`, `Avatar`, `TimelineRow`, `LinkLabel`, `EmptyState`, `Pill`, `Chip`,
    `ProcessingIndicator`, `StepIndicator`, `TabStrip`, `AvatarStack`, `UiButton`, `ClickRow`)
  - `Collaborator.Dev.EditorGate` -> `Collaborator.EditorTools.Dev.EditorGate`
### Changed
- Brought under the workspace package standard: editor code now lives directly in `Editor/` (was
  `Editor/Collaborator/`), one type per file. No behaviour change; settings, sign-in and stored keys
  carry over.
- README rewritten in the standard format; package summary, description, tags and website added.
