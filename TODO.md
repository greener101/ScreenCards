# ScreenCards TODO

## Settings UI

- [x] Replace the remaining classic Windows controls in the Settings window with controls matching the ScreenCards visual style.
  - Restyle combo boxes and their opened drop-down lists.
  - Restyle sliders, slider thumbs and tracks.
  - Check text boxes, checkboxes and buttons for the same issue.
  - Provide consistent normal, hover, pressed, focused and disabled states.
  - Preserve readable contrast in the light theme.

- [x] Fix the initial position of the Settings window.
  - Open it in the center of the active monitor rather than partially below the screen.
  - Use the monitor working area so the taskbar is not covered.
  - Clamp the complete window inside the visible working area.
  - Account for mixed-DPI and differently sized monitors.
  - If the content is taller than the available area, keep the header and action buttons visible and scroll only the settings content.

## Updates and releases

- [x] Connect the `Check for updates` button to GitHub Releases.
  - Query the latest published ScreenCards release.
  - Compare its semantic version and build number with the installed version.
  - Clearly distinguish Stable and Beta release channels.
  - Offer to download the update when a newer compatible release exists.
  - Verify the downloaded package before installation.
  - Close ScreenCards safely, install the update and restart the application.

- [x] Add an optional update check during application startup.
  - Do not block startup while checking.
  - Notify the user only when an update is available or the check requires action.
  - Let the user postpone or skip an offered version.
  - Add a Settings option to enable or disable automatic update checks.

