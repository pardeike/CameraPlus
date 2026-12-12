using Brrainz;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using static CameraPlus.CameraPlusMain;

namespace CameraPlus
{
	public class CameraPlusMain : Mod
	{
		public static CameraPlusSettings Settings;
		public static float orthographicSize = -1f;

		// For other mods: set temporarily to true to skip Camera+ drawing. Callers own
		// this global flag and must restore it from a finally block.
		public static bool skipCustomRendering = false;

		public CameraPlusMain(ModContentPack content) : base(content)
		{
			Settings = GetSettings<CameraPlusSettings>();

			var harmony = new Harmony("net.pardeike.rimworld.mod.camera+");
			harmony.PatchAll(typeof(CameraPlusMain).Assembly);

			CrossPromotion.Install(76561197973010050);
		}

		public override void DoSettingsWindowContents(Rect inRect)
			=> Settings.DoWindowContents(inRect);

		public override string SettingsCategory() => "Camera+";
	}

	[HarmonyPatch(typeof(CameraDriver), nameof(CameraDriver.Update))]
	static class CameraDriver_Update_Patch
	{
		static readonly MethodInfo m_SetRootSizeOriginal = AccessTools.PropertySetter(typeof(CameraDriver), nameof(CameraDriver.RootSize));
		static readonly MethodInfo m_SetRootSize = SymbolExtensions.GetMethodInfo(() => SetRootSize(null, 0f));

		static void SetRootSize(CameraDriver driver, float rootSize)
		{
			if (driver == null)
			{
				var info = Harmony.GetPatchInfo(AccessTools.Method(typeof(CameraDriver), nameof(CameraDriver.Update)));
				var owners = info?.Owners == null
					? "No patch-owner information was available."
					: "Mods patching CameraDriver.Update: " + string.Join(" ", info.Owners);
				Log.ErrorOnce("Unexpected null camera driver. Looks like a mod conflict. " + owners, 506973465);
				return;
			}

			if (Event.current?.shift == true || Settings?.zoomToMouse != true)
			{
				driver.rootSize = rootSize;
				return;
			}

			if (driver.rootSize != rootSize)
			{
				driver.ApplyPositionToGameObject();
				// Anchor zoom to the camera plane even when a mod picks objects on another floor.
				var mouse = UI.MousePositionOnUI;
				var oldMousePos = UI.UIToMapPosition(mouse);
				driver.rootSize = rootSize;
				driver.ApplyPositionToGameObject();
				driver.rootPos += oldMousePos - UI.UIToMapPosition(mouse);
			}
		}

		public static void Prefix(CameraDriver __instance)
		{
			if (Settings?.disableCameraShake == true && __instance?.shaker != null)
				__instance.shaker.curShakeMag = 0;
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
			=> instructions.MethodReplacer(m_SetRootSizeOriginal, m_SetRootSize);
	}

	[HarmonyPatch(typeof(TimeControls), nameof(TimeControls.DoTimeControlsGUI))]
	static class TimeControls_DoTimeControlsGUI_Patch
	{
		public static void Prefix() => Tools.HandleHotkeys();
	}

	[HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
	static class DynamicDrawManager_DrawDynamicThings_Patch
	{
		static void Postfix(Map ___map)
		{
			using var measure = PerfMetrics.Measure("DynamicDrawManager.DrawDynamicThings.Postfix");
			if (___map != null
				&& ___map.Disposed == false
				&& object.ReferenceEquals(___map, Find.CurrentMap)
				&& skipCustomRendering == false)
				DotDrawer.DrawDots(___map);
		}
	}

	[HarmonyPatch(typeof(MoteMaker), nameof(MoteMaker.ThrowText))]
	[HarmonyPatch([typeof(Vector3), typeof(Map), typeof(string), typeof(Color), typeof(float)])]
	static class MoteMaker_ThrowText_Patch
	{
		public static bool Prefix(Vector3 loc)
		{
			if (skipCustomRendering)
				return true;

			var settings = Settings;

			if (settings?.suppressFloatingText != true)
				return true;

			var cameraDriver = Current.cameraDriverInt;
			if (cameraDriver == null || cameraDriver.CurrentZoom == CameraZoomRange.Closest)
				return true;

			if (settings.mouseOverShowsLabels)
				return Tools.MouseDistanceSquared(loc, true) <= 2.25f; // TODO

			return false;
		}
	}

	[HarmonyPatch(typeof(OverlayDrawer), "RenderForbiddenOverlay")]
	static class DrawAllOverlaysPatch
	{
		[HarmonyPriority(10000)]
		public static bool Prefix(Thing t)
		{
			if (t is not Corpse)
				return true;
			return FastUI.CurUICellSize > Settings.hideDeadPawnsBelow;
		}
	}

	// Dubs Performance Analyzer patch on PawnUIOverlay.DrawPawnGUIOverlay needs to be turned off
	//
	[HarmonyPatch]
	static class Analyzer_Fixes_H_DrawNamesFix_Prefix_Patch
	{
		public static bool Prepare() => TargetMethod() != null;
		public static MethodInfo TargetMethod() => AccessTools.Method("Analyzer.Fixes.H_DrawNamesFix:Prefix");
		public static bool Prefix(ref bool __result)
		{
			__result = true;
			return false;
		}
	}

	// if we zoom in a lot, tiny font labels look very out of place
	// so we make them bigger with the available fonts
	//
	[HarmonyPatch(typeof(GenMapUI), nameof(GenMapUI.DrawThingLabel))]
	[HarmonyPatch([typeof(Vector2), typeof(string), typeof(Color)])]
	static class GenMapUI_DrawThingLabel_Patch
	{
		static readonly MethodInfo m_GetAdaptedGameFont = SymbolExtensions.GetMethodInfo(() => GetAdaptedGameFont(0f));

		static GameFont GetAdaptedGameFont(float rootSize)
		{
			if (rootSize < 11f) // TODO
				return GameFont.Medium;
			if (rootSize < 15f) // TODO
				return GameFont.Small;
			return GameFont.Tiny;
		}

		[HarmonyPriority(10000)]
		public static bool Prefix(Vector2 screenPos)
		{
			if (skipCustomRendering)
				return true;

			return Tools.ShouldShowLabel(null, screenPos);
		}

		// we replace the first "GameFont.Tiny" with "GetAdaptedGameFont()"
		//
		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			var firstInstruction = true;
			foreach (var instruction in instructions)
			{
				if (firstInstruction && instruction.LoadsConstant(0))
				{
					yield return new CodeInstruction(OpCodes.Call, Refs.p_CameraDriver);
					yield return new CodeInstruction(OpCodes.Call, Refs.p_RootSize);
					yield return new CodeInstruction(OpCodes.Call, m_GetAdaptedGameFont);
					firstInstruction = false;
				}
				else
					yield return instruction;
			}
		}
	}

	// map our new camera settings to meaningful enum values
	//
	[HarmonyPatch(typeof(CameraDriver), nameof(CameraDriver.CurrentZoom), MethodType.Getter)]
	static class CameraDriver_CurrentZoom_Patch
	{
		// these values are from vanilla. we remap them to the range [30..40] - 60 depending on UIScale
		const float size0 = 12f;
		const float size1 = 13.8f;
		const float size2 = 42f;
		const float size3 = 57f;

		public static bool Prefix(ref CameraZoomRange __result, float ___rootSize)
		{
			var lerped = Tools.LerpRootSize(___rootSize);
			var lowerBound = 45 - (Prefs.UIScale - 1) * 15;
			if (lerped < GenMath.LerpDouble(12, 57, lowerBound, 60, size0))
				__result = CameraZoomRange.Closest;
			else if (lerped < GenMath.LerpDouble(12, 57, lowerBound, 60, size1))
				__result = CameraZoomRange.Close;
			else if (lerped < GenMath.LerpDouble(12, 57, lowerBound, 60, size2))
				__result = CameraZoomRange.Middle;
			else if (lerped < GenMath.LerpDouble(12, 57, lowerBound, 60, size3))
				__result = CameraZoomRange.Far;
			else
				__result = CameraZoomRange.Furthest;
			return false;
		}
	}

	[HarmonyPatch(typeof(CameraDriver), "ApplyPositionToGameObject")]
	static class CameraDriver_ApplyPositionToGameObject_Patch
	{
		const float vanillaCloseCameraHeight = 15f;
		const float vanillaCameraHeightRange = 50f;
		const float vanillaNearClipPlane = 0.5f;

		static readonly MethodInfo m_ApplyZoom = SymbolExtensions.GetMethodInfo(() => ApplyZoom(null, null));

		static bool Prefix(CameraDriver __instance)
		{
			if (__instance == null)
				return false;

			try
			{
				return __instance.gameObject != null;
			}
			catch (NullReferenceException)
			{
				return false;
			}
		}

		static void ApplyZoom(CameraDriver driver, Camera camera)
		{
			if (driver == null || camera == null)
				return;

			var newOrthographicSize = Tools.LerpRootSize(driver.rootSize);
			camera.orthographicSize = newOrthographicSize;
			orthographicSize = newOrthographicSize;

			var vanillaHeight = VanillaCameraHeight(driver.rootSize);
			driver.rootPos.y = Mathf.Max(Mathf.Lerp(vanillaHeight, vanillaCloseCameraHeight, Settings?.soundNearness ?? 0f), 0.1f);

			var currentPos = driver.rootPos + (driver.shaker?.ShakeOffset ?? Vector3.zero);
			camera.transform.position = currentPos;
			if (driver.reverbDummy != null)
			{
				var reverbPosition = currentPos;
				reverbPosition.y = vanillaCloseCameraHeight + vanillaCameraHeightRange;
				driver.reverbDummy.transform.position = reverbPosition;
			}

			camera.nearClipPlane = vanillaNearClipPlane;
			camera.farClipPlane = Mathf.Max(currentPos.y * 2.5f, 500f);

			if (driver.config != null)
			{
				driver.config.dollyRateKeys = Tools.GetDollyRateKeys(newOrthographicSize);
				driver.config.dollyRateScreenEdge = Tools.GetDollyRateScreenEdge(newOrthographicSize);
				driver.config.camSpeedDecayFactor = Tools.GetDollySpeedDecay(newOrthographicSize);
			}
		}

		static float VanillaCameraHeight(float rootSize)
			=> vanillaCloseCameraHeight
			+ (rootSize - CameraPlusSettings.minRootInput) / (CameraPlusSettings.maxRootInput - CameraPlusSettings.minRootInput) * vanillaCameraHeightRange;


		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			int count = 0;
			foreach (var instruction in instructions)
			{
				bool retInstruction = instruction.opcode == OpCodes.Ret;
				if (retInstruction)
				{
					count++;
					if (count == 2)
					{
						instruction.opcode = OpCodes.Ldarg_0;
					}
				}
					
				yield return instruction;
			}
			yield return new CodeInstruction(OpCodes.Ldarg_0);
			yield return new CodeInstruction(OpCodes.Call, Refs.p_MyCamera);
			yield return new CodeInstruction(OpCodes.Call, m_ApplyZoom);
			yield return new CodeInstruction(OpCodes.Ret);
		}
	}

	// here, we basically add a "var lerpedRootSize = Main.LerpRootSize(this.rootSize);" to
	// the beginning of this method and replace every "this.rootSize" witn "lerpedRootSize"
	//
	[HarmonyPatch(typeof(CameraDriver), nameof(CameraDriver.CurrentViewRect), MethodType.Getter)]
	static class CameraDriver_CurrentViewRect_Patch
	{
		static readonly MethodInfo m_Main_LerpRootSize = SymbolExtensions.GetMethodInfo(() => Tools.LerpRootSize(default));

		public static IEnumerable<CodeInstruction> Transpiler(ILGenerator generator, IEnumerable<CodeInstruction> instructions)
		{
			var v_lerpedRootSize = generator.DeclareLocal(typeof(float));

			// store lerped rootSize in a new local var
			//
			yield return new CodeInstruction(OpCodes.Ldarg_0);
			yield return new CodeInstruction(OpCodes.Call, Refs.p_RootSize);
			yield return new CodeInstruction(OpCodes.Call, m_Main_LerpRootSize);
			yield return new CodeInstruction(OpCodes.Stloc, v_lerpedRootSize);

			var previousCodeWasLdArg0 = false;
			foreach (var instr in instructions)
			{
				var instruction = instr; // make it writeable

				if (instruction.opcode == OpCodes.Ldarg_0)
				{
					previousCodeWasLdArg0 = true;
					continue; // do not emit the code
				}

				if (previousCodeWasLdArg0)
				{
					previousCodeWasLdArg0 = false;

					// looking for Ldarg.0 followed by Ldfld rootSize
					//
					if (instruction.Calls(Refs.p_RootSize))
						instruction = new CodeInstruction(OpCodes.Ldloc, v_lerpedRootSize);
					else
						yield return new CodeInstruction(OpCodes.Ldarg_0); // repeat the code we did not emit in the first check
				}

				yield return instruction;
			}
		}
	}

	[HarmonyPatch]
	static class SaveOurShip2BackgroundPatch
	{
		public static bool Prepare() => TargetMethod() != null && mCenter != null;
		public static MethodBase TargetMethod() { return AccessTools.Method("SaveOurShip2.MeshRecalculateHelper:RecalculateMesh"); }
		public static readonly MethodInfo mCenter = CenterGetter();

		static MethodInfo CenterGetter()
		{
			var type = AccessTools.TypeByName("SaveOurShip2.SectionThreadManager");
			return type == null ? null : AccessTools.PropertyGetter(type, "Center");
		}

		public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			var state = 0;
			foreach (var code in instructions)
			{
				switch (state)
				{
					case 0:
						if (code.opcode == OpCodes.Ldsflda && code.operand is MethodInfo method && method == mCenter)
							state = 1;
						break;
					case 1:
						if (code.opcode == OpCodes.Sub)
							state = 2;
						break;
					case 2:
						state = 3;
						break;
					case 3:
						yield return new CodeInstruction(OpCodes.Ldc_R4, 4f);
						yield return new CodeInstruction(OpCodes.Mul);
						state = 0;
						break;
				}
				yield return code;
			}
		}
	}

	[HarmonyPatch(typeof(Map), nameof(Map.MapUpdate))]
	static class Map_MapUpdate_Patch
	{
		static bool done = false;

		public static bool Prepare() => ModLister.HasActiveModWithName("Save Our Ship 2");

		static FieldInfo PlanetMaterialField(string typeName)
		{
			var type = AccessTools.TypeByName($"SaveOurShip2.{typeName}");
			if (type == null)
				return null;
			return AccessTools.Field(type, "PlanetMaterial");
		}

		static void FixSoSMaterial()
		{
			done = true;
			var fPlanetMaterial = PlanetMaterialField("RenderPlanetBehindMap") ?? PlanetMaterialField("ResourceBank");
			if (fPlanetMaterial == null)
				return;
			var mat = fPlanetMaterial.GetValue(null) as Material;
			if (mat == null)
				return;
			mat.mainTextureOffset = new Vector2(0.3f, 0.3f);
			mat.mainTextureScale = new Vector2(0.4f, 0.4f);
		}

		public static void Postfix(Map __instance)
		{
			if (done)
				return;
			// Skip world renderer check as the API has changed in RimWorld 1.6
			if (Find.CurrentMap != __instance)
				return;
			FixSoSMaterial();
		}
	}

	[HarmonyPatch(typeof(KeyBindingDef), nameof(KeyBindingDef.KeyDownEvent), MethodType.Getter)]
	static class KeyBindingDef_KeyDownEvent_Patch
	{
		static bool wasDown = false;
		static bool downInsideTick = false;

		public static void CleanupAtEndOfFrame()
		{
			if (Current.ProgramState != ProgramState.Playing)
				return;

			if (Event.current.type == EventType.KeyUp && KeyBindingDefOf.TogglePause.IsDown == false)
				wasDown = false;

			downInsideTick = false;
		}

		public static bool Prefix(KeyBindingDef __instance, ref bool __result)
		{
			if (__instance != KeyBindingDefOf.TogglePause)
				return true;

			if (__instance.IsDown && wasDown == false)
			{
				wasDown = true;
				downInsideTick = true;
			}

			__result = downInsideTick;
			return false;
		}
	}

	[HarmonyPatch(typeof(Root), nameof(Root.OnGUI))]
	static class Root_OnGUI_Patch
	{
		public static void Postfix() => KeyBindingDef_KeyDownEvent_Patch.CleanupAtEndOfFrame();
	}

	[HarmonyPatch(typeof(Game), (nameof(Game.UpdatePlay)))]
	static class Game_UpdatePlay_Patch
	{
		static DateTime lastChange = DateTime.MinValue;
		static bool eventFired = false;

		// TODO make snapback configurable

		public static void Postfix()
		{
			var tickManager = Current.gameInt?.tickManager;
			if (tickManager == null)
				return;

			if (Tools.HasSnapback && tickManager.Paused == false)
				Tools.RestoreSnapback();

			if (KeyBindingDefOf.TogglePause?.IsDown == true && tickManager.Paused)
			{
				var now = DateTime.Now;
				if (lastChange == DateTime.MinValue)
					lastChange = now;
				else if (eventFired == false && now.Subtract(lastChange).TotalSeconds > 1)
				{
					Tools.CreateSnapback();
					eventFired = true;
				}
			}
			else
			{
				lastChange = DateTime.MinValue;
				eventFired = false;
			}
		}
	}

	[HarmonyPatch(typeof(TickManager), nameof(TickManager.TogglePaused))]
	static class TickManager_TogglePaused_Patch
	{
		public static void Postfix(TickManager __instance)
		{
			if (Tools.HasSnapback && __instance?.Paused == false)
				Tools.RestoreSnapback();
		}
	}

	[HarmonyPatch(typeof(MainTabWindow_Menu), nameof(MainTabWindow_Menu.PreOpen))]
	static class MainTabWindow_Menu_PreOpen_Patch
	{
		public static void Postfix() => Tools.ResetSnapback();
	}

	[HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
	static class UIRoot_Play_UIRootOnGUI_Patch
	{
		public static void Postfix()
		{
			KeyBindingDef_KeyDownEvent_Patch.CleanupAtEndOfFrame();

			if (Tools.HasSnapback == false)
				return;

			var rect = new Rect(0, 0, UI.screenWidth, UI.screenHeight);
			var color = GUI.color;
			GUI.color = new Color(0, 0, 0, 0.5f);
			Widgets.DrawBox(rect, 20);
			GUI.color = color;
		}
	}
}
