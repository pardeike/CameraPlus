# Harmony Patch Inventory

This inventory is grouped by subsystem. It covers all current Harmony patches in `Source`.

## Startup And State

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `UIRoot_Entry.Init` | `Assets.cs` | Postfix | Resolves native marker shader defs, initializes default marker rules, watches custom marker PNGs, and shows version notice. | Startup ordering, shader def failures, file watcher churn. |
| `World.FinalizeInit` | `CameraSettings.cs` | Postfix | Refreshes `CameraSettings.settings` to the current world's component. | Static pointer correctness after loading worlds. |
| `Widgets.WidgetsOnGUI` | `CheckBoxPaintingObserver.cs` | Postfix | Observes RimWorld checkbox-painting state so the customization dialog can disable dragging while checkbox painting is active. | GUI event timing only. |

## Cache Lifecycle

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `Game.DeinitAndRemoveMap(Map, bool)` | `MarkerCacheLifecycle.cs` | Prefix | Removes all marker materials for a map before it is discarded. | Cache cleanup ordering; should remain idempotent. |
| `Pawn.DeSpawn(DestroyMode)` | `MarkerCacheLifecycle.cs` | Prefix | Removes the despawned pawn from `MarkerCache`. | Cache cleanup ordering; should remain idempotent. |
| `Pawn.Destroy(DestroyMode)` | `MarkerCacheLifecycle.cs` | Prefix | Removes the destroyed pawn from `MarkerCache`. | Cache cleanup ordering; should remain idempotent. |
| `SilhouetteUtility.NotifyGraphicDirty(Thing)` | `MarkerCacheLifecycle.cs` | Postfix | Invalidates a pawn's marker materials and sampled body color when RimWorld invalidates its graphics. | Must stay aligned with RimWorld's graphics-dirty lifecycle. |

## Camera Controls

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `CameraDriver.Update` | `Main.cs` | Prefix and transpiler | Clears camera shake when disabled and replaces `RootSize` assignment with zoom-to-mouse-aware setter. | IL-shape dependency; mod conflicts on `CameraDriver.Update`; null-driver conflict logging. |
| `TimeControls.DoTimeControlsGUI` | `Main.cs` | Prefix | Handles CameraPlus shortcut keys every GUI pass. | Input handling can consume events used by other UI. |
| `CameraDriver.CurrentZoom` getter | `Main.cs` | Prefix | Replaces vanilla zoom enum mapping with mapping over CameraPlus' extended zoom range. | Downstream code relying on vanilla zoom bands changes behavior. |
| `CameraDriver.ApplyPositionToGameObject` | `Main.cs` | Transpiler | Applies mapped orthographic size, camera height, clipping planes, FOV, and movement-speed config. | High-risk transpiler on a core camera method. |
| `CameraDriver.CurrentViewRect` getter | `Main.cs` | Transpiler | Uses effective mapped root size for view rect calculations. | View culling and UI-to-map calculations can shift if wrong. |

## Marker And Label Rendering

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `DynamicDrawManager.DrawDynamicThings` | `Main.cs` | Postfix | Draws CameraPlus dots, silhouettes, custom markers, and edge indicators for normally spawned pawns and pawns held by spawned flyers when the patched manager belongs to the current map. | Hot path; scans spawned pawns plus the def-specific lists for spawned flyer types. |
| `MoteMaker.ThrowText(Vector3, Map, string, Color, float)` | `Main.cs` | Prefix | Suppresses floating text when its independent setting is enabled and the camera is zoomed out, except close mouse-reveal cases. | User-visible feedback can disappear if the setting or zoom check is wrong. |
| `OverlayDrawer.RenderForbiddenOverlay` | `Main.cs` | Prefix | Hides corpse forbidden overlays when dead pawns are hidden by zoom threshold. | Overlay suppression can hide information. |
| `GenMapUI.DrawThingLabel(Vector2, string, Color)` | `Main.cs` | Prefix and transpiler | Hides thing labels by zoom/mouse rules and uses larger fonts when heavily zoomed in. | Label visibility and font selection. |
| `PawnRenderer.RenderPawnAt(Vector3, Rot4?, bool)` | `DotTools.cs` | Prefix | Suppresses vanilla pawn body draw when a marker should replace it. | Very hot; incorrect decision hides pawns. |
| `Vehicles.Rendering.VehicleRenderer.DynamicDrawPhaseAt` | `DotTools.cs` | Reflection target, Prefix | Suppresses the Vehicle Framework body during `DrawPhase.Draw` when a marker replaces it, while leaving the framework's surrounding pawn draw method active. | Optional mod API and private-field shape; `Prepare` verifies both before patching. |
| `SelectionDrawer.DrawSelectionBracketFor` | `DotTools.cs` | Prefix | Suppresses ordinary selection brackets when a marker replaces pawn rendering, but preserves calls with a caller-supplied material. | Selection readability and third-party selection semantics. |
| `PawnUIOverlay.DrawPawnGUIOverlay` | `DotTools.cs` | Prefix | Suppresses pawn GUI overlay for marker-rendered pawns. | Name/status overlays can disappear. |
| `SilhouetteUtility.ShouldDrawSilhouette` | `DotTools.cs` | Prefix | Prevents vanilla silhouettes when CameraPlus markers are active or explicitly off. | Interaction with RimWorld silhouette cache. |
| `GenMapUI.DrawPawnLabel(Pawn, Vector2, float, float, Dictionary<string,string>, GameFont, bool, bool)` | `DotTools.cs` | Prefix | Hides pawn labels by marker/zoom/mouse rules for normally spawned pawns and pawns represented by a spawned flyer; calls for pawns CameraPlus cannot represent pass through. | Hot label path; `truncateToWidth == 9999f` guard matters. |

## Edge Marker Interface Clearance

Most of these patches save the current `GUI.matrix` in a first-priority prefix, apply one of four independently animated two-axis area offsets, and restore the exact saved matrix in a last-priority finalizer. A last-priority postfix passively records the vanilla region's current rectangle for collision decisions on the next frame. Side markers are tested against its vertical span and top or bottom markers against its horizontal span. Bottom corner offsets are measured from the top of the 35-pixel main-tab bar rather than the physical screen edge, so the reserved bar height is not counted twice. Messages are the exception: RimWorld draws each one through an immediate window that resets the GUI matrix, so its calculated rectangle receives the same top-left offset directly.

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `ResourceReadout.ResourceReadoutOnGUI` | `EdgeUIInsets.cs` | Prefix, postfix, and finalizer | Moves the top-left resource list horizontally for left markers and vertically for top markers that intersect its observed rectangle. | Compatibility with other patches that intentionally replace the GUI matrix inside the same method. |
| `Message.CalculateRect` | `EdgeUIInsets.cs` | Prefix and postfix | Moves each vanilla top-left message with the resource-list group and observes its original rectangle for stable collision decisions. | Other patches that replace vanilla message positioning; messages drawn by mods outside the vanilla stack are not included. |
| `MouseoverReadout.MouseoverReadoutOnGUI` | `EdgeUIInsets.cs` | Prefix, postfix, and finalizer | Moves the bottom-left mouseover readout horizontally for left markers and vertically for bottom markers that intersect its current row rectangle. | Same scoped GUI-matrix compatibility risk. |
| `GlobalControls.GlobalControlsOnGUI` | `EdgeUIInsets.cs` | Prefix, postfix, and finalizer | Moves the bottom-right play controls, date/weather details, and letters horizontally for right markers and vertically for bottom markers that intersect their combined observed rectangle. | Broad but UI-only method; affects other controls drawn inside this method. |
| `AlertsReadout.AlertsReadoutOnGUI` | `EdgeUIInsets.cs` | Prefix, postfix, and finalizer | Adds the alert stack to the bottom-right observation and moves it with the status text and controls as one visual block. | Same scoped GUI-matrix compatibility risk. |
| `MapGizmoUtility.MapUIOnGUI` | `EdgeUIInsets.cs` | Prefix, postfix, and finalizer | Adds the actual vanilla gizmo-grid span to the bottom-right observed rectangle and moves the grid with that channel. | May move gizmos supplied by other mods through the vanilla grid, which is intentional for clearance. |

Perf builds add these patches only when `CameraPlusPerf=true`:

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `DynamicDrawManager.DrawDynamicThings` | `PerfSlowGamePatches.cs` | Prefix, `Priority.Last` | Injects configurable busy-wait delay for performance test scenarios. | Test-only slowdown; must stay out of release builds. |
| `PawnRenderer.RenderPawnInternal(PawnDrawParms)` | `PerfSlowGamePatches.cs` | Reflection target, Prefix, `Priority.Last` | Injects configurable busy-wait delay for performance test scenarios. | Test-only slowdown; private method shape. |
| `PawnUIOverlay.DrawPawnGUIOverlay` | `PerfSlowGamePatches.cs` | Prefix, `Priority.Last` | Injects configurable busy-wait delay for performance test scenarios. | Test-only slowdown; must stay out of release builds. |
| `GenMapUI.DrawPawnLabel(Pawn, Vector2, float, float, Dictionary<string,string>, GameFont, bool, bool)` | `PerfSlowGamePatches.cs` | Prefix, `Priority.Last` | Injects configurable busy-wait delay for performance test scenarios. | Test-only slowdown; must stay out of release builds. |
| `PawnRenderer.DynamicDrawPhaseAt(DrawPhase, Vector3, Rot4?, bool)` | `PerfRendererPhasePatches.cs` | Prefix | Skips vanilla renderer phases for pawns already replaced by CameraPlus markers and records `renderer_phase.skip.*` counters. | Experimental renderer shortcut; keep out of normal builds until compatibility with layered apparel, weapons, overlays, vehicles, and other renderer patches has been reviewed separately. |

## Snapback And Pause Handling

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `KeyBindingDef.KeyDownEvent` getter | `Main.cs` | Prefix | Makes pause key-down behave like a one-frame event for snapback handling. | Input semantics for `TogglePause`. |
| `Root.OnGUI` | `Main.cs` | Postfix | Cleans pause-key state at end of GUI frame. | GUI event timing. |
| `Game.UpdatePlay` | `Main.cs` | Postfix | Creates snapback after holding pause while paused and restores when unpaused. | Uses wall-clock time and coroutine restore. |
| `TickManager.TogglePaused` | `Main.cs` | Postfix | Restores snapback when pause toggles off. | Time-speed restoration. |
| `MainTabWindow_Menu.PreOpen` | `Main.cs` | Postfix | Clears pending snapback before opening main menu. | Low. |
| `UIRoot_Play.UIRootOnGUI` | `Main.cs` | Postfix | Draws full-screen border overlay while snapback is armed. | GUI overdraw. |

## Compatibility Patches

| Target | File | Patch | Purpose | Risk |
| --- | --- | --- | --- | --- |
| `Analyzer.Fixes.H_DrawNamesFix:Prefix` | `Main.cs` | Reflection target, Prefix | Disables Dubs Performance Analyzer draw-name fix by forcing true result and skipping original. | Depends on optional mod internals. |
| `SaveOurShip2.MeshRecalculateHelper:RecalculateMesh` | `Main.cs` | Reflection target, Transpiler | Scales Save Our Ship 2 background mesh calculation. | Optional mod IL-shape dependency. |
| `Map.MapUpdate` | `Main.cs` | Postfix, gated by active Save Our Ship 2 | Adjusts Save Our Ship 2 planet background material once per session. | Optional mod internals and static one-shot state. |

## Transpiler Fragility Notes

The transpilers rely on method names, property getters, and local IL shape from the publicised RimWorld assemblies. A successful compile after updating `Krafs.Rimworld.Ref` does not prove the transpiler still edits the intended instruction sequence. In-game verification should include:

- zooming in/out while the mouse is over recognizable map cells.
- checking the current view rect by looking for culling or edge-marker drift.
- observing labels and markers at close, middle, far, and furthest zoom.
- loading with Vehicle Framework, Save Our Ship 2, and Dubs Performance Analyzer when those compat paths are in scope.
