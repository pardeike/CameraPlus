using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CameraPlus.BridgeTools
{
	internal static class MarkerRenderStateTests
	{
		const string patchOwner = "net.pardeike.cameraplus.render-state-tests";
		const string injectedFailure = "CameraPlus render-state test failure after blit.";
		static Texture testSource;
		static bool failAfterBlit;

		internal static object Run()
		{
			if (Assets.MarkerCopyShader == null)
				return new { success = false, error = "The CameraPlus marker-copy shader must be loaded." };

			var originalTarget = RenderTexture.active;
			var createMarker = AccessTools.Method(typeof(MarkerCache), "CreateMarkerTexture");
			var blit = AccessTools.Method(typeof(Graphics), nameof(Graphics.Blit), new[] { typeof(Texture), typeof(RenderTexture), typeof(Material) });
			var harmony = new Harmony(patchOwner);
			Texture2D source = null;
			RenderTexture sentinel = null;
			try
			{
				source = new Texture2D(2, 2, TextureFormat.ARGB32, false) { name = "CameraPlusRenderStateTest" };
				source.SetPixels(new[] { Color.white, Color.red, Color.green, Color.blue });
				source.Apply();
				sentinel = new RenderTexture(8, 8, 0) { name = "CameraPlusRenderStateSentinel" };
				if (sentinel.Create() == false)
					throw new InvalidOperationException("Could not create the render-state test target.");

				testSource = source;
				harmony.Patch(blit, postfix: new HarmonyMethod(typeof(MarkerRenderStateTests), nameof(ThrowAfterBlit)));
				var cases = new[]
				{
					RunCase("null target, successful blit", null, false, source, createMarker),
					RunCase("existing target, successful blit", sentinel, false, source, createMarker),
					RunCase("null target, failed blit", null, true, source, createMarker),
					RunCase("existing target, failed blit", sentinel, true, source, createMarker)
				};
				return new
				{
					success = Array.TrueForAll(cases, item => item.success),
					modVersion = typeof(MarkerCache).Assembly.GetName().Version?.ToString(),
					cases
				};
			}
			finally
			{
				failAfterBlit = false;
				testSource = null;
				harmony.Unpatch(blit, HarmonyPatchType.Postfix, patchOwner);
				RenderTexture.active = originalTarget;
				if (sentinel != null)
				{
					sentinel.Release();
					UnityEngine.Object.Destroy(sentinel);
				}
				if (source != null)
					UnityEngine.Object.Destroy(source);
			}
		}

		static CaseResult RunCase(string name, RenderTexture previous, bool shouldFail, Texture source, MethodInfo createMarker)
		{
			RenderTexture generated = null;
			RenderTexture.active = previous;
			failAfterBlit = shouldFail;
			try
			{
				var failureObserved = false;
				try
				{
					generated = (RenderTexture)createMarker.Invoke(null, new object[] { source });
				}
				catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException failure && failure.Message == injectedFailure)
				{
					failureObserved = true;
				}

				var targetPreserved = ReferenceEquals(RenderTexture.active, previous);
				var operationMatches = shouldFail ? failureObserved : generated != null && generated.IsCreated();
				return new CaseResult
				{
					name = name,
					success = targetPreserved && operationMatches,
					targetPreserved = targetPreserved,
					failureObserved = failureObserved,
					expectedTarget = previous?.name,
					actualTarget = RenderTexture.active?.name
				};
			}
			finally
			{
				failAfterBlit = false;
				RenderTexture.active = previous;
				if (generated != null)
				{
					generated.Release();
					UnityEngine.Object.Destroy(generated);
				}
			}
		}

		static void ThrowAfterBlit(Texture source)
		{
			if (failAfterBlit && ReferenceEquals(source, testSource))
				throw new InvalidOperationException(injectedFailure);
		}

		sealed class CaseResult
		{
			public string name;
			public bool success;
			public bool targetPreserved;
			public bool failureObserved;
			public string expectedTarget;
			public string actualTarget;
		}
	}
}
