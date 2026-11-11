using HarmonyLib;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Verse;
using ShaderRegistry = Waylith.Rendering.ShaderRegistry;
using static CameraPlus.CameraPlusMain;
using SystemFileSystemWatcher = global::System.IO.FileSystemWatcher;

namespace CameraPlus
{
	[HarmonyPatch]
	[StaticConstructorOnStartup]
	public static class Assets
	{
		public static string CameraPlusFolderPath => GenFilePaths.FolderUnderSaveData("CameraPlus");
		static SystemFileSystemWatcher watcher;

		public static readonly Texture2D innerColonistTexture = ContentFinder<Texture2D>.Get("InnerColonistMarker", true);
		public static readonly Texture2D outerColonistTexture = ContentFinder<Texture2D>.Get("OuterColonistMarker", true);
		public static readonly Texture2D innerAnimalTexture = ContentFinder<Texture2D>.Get("InnerAnimalMarker", true);
		public static readonly Texture2D outerAnimalTexture = ContentFinder<Texture2D>.Get("OuterAnimalMarker", true);
		public static readonly Texture2D innerEntityTexture = ContentFinder<Texture2D>.Get("InnerEntityMarker", true);
		public static readonly Texture2D outerEntityTexture = ContentFinder<Texture2D>.Get("OuterEntityMarker", true);
		public static readonly Texture2D colorBackgroundPattern = ContentFinder<Texture2D>.Get("ColorBackgroundPattern", true);
		public static readonly Texture2D editoBackgroundPattern = ContentFinder<Texture2D>.Get("EditorBackgroundPattern", true);
		public static readonly Texture2D swatchBackgroundPattern = ContentFinder<Texture2D>.Get("SwatchBackgroundPattern", true);
		public static readonly Texture2D[] steppers = [ContentFinder<Texture2D>.Get("StepperUp", true), ContentFinder<Texture2D>.Get("StepperDown", true)];
		public static readonly Texture2D bracket = ContentFinder<Texture2D>.Get("Bracket", true);
		public static readonly Texture2D columnHeaderPreview = ContentFinder<Texture2D>.Get("ColumnHeaderPreview", true);
		public static readonly Texture2D columnHeader = ContentFinder<Texture2D>.Get("ColumnHeader", true);
		public static readonly Texture2D columnHeaderSelected = ContentFinder<Texture2D>.Get("ColumnHeaderSelected", true);
		public static readonly Texture2D deleteTagButton = ContentFinder<Texture2D>.Get("TagDelete", true);
		public static readonly Texture2D deleteColorButton = ContentFinder<Texture2D>.Get("DeleteColorButton", true);
		public static readonly Texture2D valueChangerMouseAttachment = ContentFinder<Texture2D>.Get("ValueChanger", true);
		public static readonly Texture2D rowDragMouseAttachment = ContentFinder<Texture2D>.Get("RowDrag", true);
		public static readonly Texture2D colorDragMouseAttachment = ContentFinder<Texture2D>.Get("ColorDrag", true);
		public static readonly Dictionary<string, Texture2D> customMarkers = [];

		public static Material previewMaterial;

		static bool initialized = false;
		static Shader borderedShader;
		static Shader outlineSeedShader;
		static Shader outlineJumpFloodShader;
		static Shader outlineCompositeShader;
		static Shader markerCopyShader;

		[HarmonyPatch(typeof(UIRoot_Entry), nameof(UIRoot_Entry.Init))]
		[HarmonyPostfix]
		public static void LoadShaders()
		{
			if (initialized)
				return;

			CameraSettings.InitDefaultDefaults();

			borderedShader = DefDatabase<ShaderDef>.GetNamed("CameraPlusBordered").Shader;
			outlineSeedShader = DefDatabase<ShaderDef>.GetNamed("CameraPlusOutlineSeed").Shader;
			outlineJumpFloodShader = DefDatabase<ShaderDef>.GetNamed("CameraPlusOutlineJumpFlood").Shader;
			outlineCompositeShader = DefDatabase<ShaderDef>.GetNamed("CameraPlusOutlineComposite").Shader;
			markerCopyShader = DefDatabase<ShaderDef>.GetNamed("CameraPlusMarkerCopy").Shader;

			previewMaterial = MaterialAllocator.Create(borderedShader);
			previewMaterial.SetTexture("_MainTex", innerColonistTexture);
			previewMaterial.SetTexture("_OutlineTex", outerColonistTexture);
			previewMaterial.renderQueue = (int)RenderQueue.Overlay;

			var newestVersion = new CameraPlusSettings().currentVersion;
			if (Settings.currentVersion < newestVersion)
			{
				Find.WindowStack.Add(new Dialog_NewVersion());
				Settings.currentVersion = newestVersion;
				LongEventHandler.ExecuteWhenFinished(Settings.Write);
			}

			LoadCustomMarkers();

			// Use alias to resolve ambiguity
			watcher = new SystemFileSystemWatcher(CameraPlusFolderPath, "*.png")
			{
				NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName
			};
			
			// Use reflection to avoid ambiguity issues with event handlers
			var watcherType = typeof(SystemFileSystemWatcher);
			var createdEvent = watcherType.GetEvent("Created");
			var changedEvent = watcherType.GetEvent("Changed");
			var renamedEvent = watcherType.GetEvent("Renamed");
			var deletedEvent = watcherType.GetEvent("Deleted");
			
			var handler = new System.IO.FileSystemEventHandler((_, _) => ScheduleLoadCustomMarkers());
			var renamedHandler = new System.IO.RenamedEventHandler((_, _) => ScheduleLoadCustomMarkers());
			
			createdEvent.AddEventHandler(watcher, handler);
			changedEvent.AddEventHandler(watcher, handler);
			renamedEvent.AddEventHandler(watcher, renamedHandler);
			deletedEvent.AddEventHandler(watcher, handler);
			watcher.EnableRaisingEvents = true;

			initialized = true;
		}

		static void ScheduleLoadCustomMarkers() => LongEventHandler.QueueLongEvent(LoadCustomMarkers, "Loading custom markers", false, null);

		static void LoadCustomMarkers()
		{
			var directoryInfo = new DirectoryInfo(CameraPlusFolderPath);
			if (!directoryInfo.Exists)
				directoryInfo.Create();
			foreach (var texture in customMarkers.Values)
				Object.Destroy(texture);
			customMarkers.Clear();
			var items = directoryInfo.GetFiles().Where(f => f.Extension.ToLower() == ".png");
			foreach (var item in items)
			{
				var texture = new Texture2D(2, 2);
				texture.LoadImage(File.ReadAllBytes(item.FullName));
				customMarkers[item.Name] = texture;
			}
			MarkerCache.Clear();
		}

		public static Shader BorderedShader => borderedShader;
		public static Shader OutlineSeedShader => outlineSeedShader;
		public static Shader OutlineJumpFloodShader => outlineJumpFloodShader;
		public static Shader OutlineCompositeShader => outlineCompositeShader;
		public static Shader MarkerCopyShader => markerCopyShader;
		public static bool IsNativeShaderRegistered(string defName)
			=> ShaderRegistry.TryResolve(defName, out _);
	}
}
