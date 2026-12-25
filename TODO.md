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

## Screenshot editor

- [x] Open the screenshot editor on double-clicking a preview card.
  - Open on the card's monitor, centered within about five-sixths of its working area.
  - Provide a standard maximize/restore button.
  - Add a `Back to card` button that restores the card to its exact previous position, including cards moved by hand.
- [x] Add freehand drawing tools.
  - Provide a pencil and a brush, with selectable color and stroke width.
  - Let users undo the last edit.
- [x] Add rectangular cropping with a visible selection and `Apply` / `Cancel` controls.
- [x] Add a `Save` button with a disk icon.
  - Save the changes to the same screenshot file and refresh the card preview.
  - If the user returns to the card with unsaved edits, let them save, discard, or continue editing.

### Editor improvements

- [x] Improve the crop preview. Dim the image outside the selection and keep the selected area bright inside a visible frame. Resize the selection using the four corner handles or drag it from the inside to move it. Apply by double-clicking the selection or using `Apply crop`.
- [x] Add a 1 px pencil width. Keep the preset swatches, add a color wheel with brightness control, and show the active color's six-digit HEX code beside the palette button. Allow editing the code in the palette.
- [x] Add a text tool with Cyrillic input, placement on the image, and standard fonts installed on the system.
- [x] Replace the brush with an eraser that erases the image and annotations along its stroke down to white.
- [x] Add circle, square, triangle, and star tools with configurable outline color and width. Preview shapes as vectors and rasterize them when placed.

### Editor refinements

- [x] Keep the opposite corner fixed when a crop handle is dragged. Capture the pointer offset before mouse capture and keep moving the entire selection when starting from the interior.
- [x] Offer Circle, Square, Triangle, and Star in one Shapes menu and show the selected shape's icon on the button.
- [x] Show a single color swatch on the toolbar. Its popup offers 12 presets and six saved custom slots, plus a palette-icon button for the color wheel.
- [x] Draw shapes outward from their center. The first point fixes the center and dragging grows the live preview around it.
- [x] Type directly into a movable dashed box on the screenshot, change its font, and commit the text to the image when switching tools.

### Card controls

- [x] Add an `Open screenshots folder` icon in the card's upper-left corner that opens the containing folder in Windows Explorer.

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

