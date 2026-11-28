using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace ITKamianets.Engine.Update
{
	public enum UpdateState
	{
		Idle,
		Checking,
		UpToDate,
		Available,
		Downloading,
		Installing,
		Failed,
	}

	/// <summary>
	/// Keeps a game on its newest GitHub release. <see cref="Check"/> reads the latest release of <see cref="Repo"/>;
	/// when it is newer than <see cref="Application.version"/>, <see cref="Install"/> takes the player to it:
	/// on Windows the installer is downloaded, checked (github.com URL, size, SHA-256 digest and, when
	/// <see cref="RequiredPublisher"/> is set, its Authenticode signature) and run silently (it replaces the game in
	/// place and starts it again); on Android and iOS the release or store page opens. Being offline is normal and
	/// never an error for the player. Anything that cannot be checked falls back to opening the release page.
	/// </summary>
	public sealed class AutoUpdater : MonoBehaviour
	{
		const string AttemptedKey = "ITKamianets.Update.AttemptedTag";

		/// <summary>Owner and name of the GitHub repository, for example <c>WebArtWork/hippodrome.temnorid.com</c>.</summary>
		public string Repo = "";
		/// <summary>File name ending of the Windows installer asset.</summary>
		public string WindowsAssetSuffix = "-Setup.exe";
		/// <summary>File name ending of the Android package asset.</summary>
		public string AndroidAssetSuffix = ".apk";
		/// <summary>Where Android and iOS players go for the update when no store page is given: the release page.</summary>
		public string StoreUrl = "";
		/// <summary>Seconds to wait for the GitHub answer before giving up quietly.</summary>
		public int TimeoutSeconds = 8;
		/// <summary>Seconds a download may go without receiving a byte before it is given up.</summary>
		public int StallSeconds = 30;
		/// <summary>
		/// When set, the installer must carry a valid Authenticode signature whose subject contains this text
		/// (for example <c>CN=IT Kamianets</c>). Leave empty only while installers are not signed yet.
		/// </summary>
		public string RequiredPublisher = "";
		/// <summary>How the updater names itself to the GitHub API (it asks for a User-Agent).</summary>
		public string UserAgent = "ITKP-Updater";

		public UpdateState State { get; private set; } = UpdateState.Idle;
		public ReleaseInfo Latest { get; private set; }
		public float Progress { get; private set; }
		public string Error { get; private set; } = "";
		public string CurrentVersion => Application.version;
		public bool Available => State == UpdateState.Available;

		/// <summary>
		/// True when an update is available and this release has not been tried before. After an attempt that did not
		/// leave the game on the new version, the game should offer the release page instead of installing again on every start.
		/// </summary>
		public bool CanInstallQuietly => Available && Latest != null && !WasAttempted(Latest.tag_name);

		public event Action Changed;

		UnityWebRequest _download;
		Coroutine _downloadRoutine;
		FileStream _verifiedInstaller;
		bool _cancelled;

		/// <summary>Asks GitHub for the latest release. Safe to call again; a check already running is left alone.</summary>
		public void Check()
		{
			if (State == UpdateState.Checking || State == UpdateState.Downloading || State == UpdateState.Installing) return;
			StartCoroutine(CheckRoutine());
		}

		public IEnumerator CheckRoutine()
		{
			if (!UpdateVerifier.IsRepoName(Repo))
			{
				Fail("No repository set.");
				yield break;
			}

			Set(UpdateState.Checking);
			using (var request = UnityWebRequest.Get("https://api.github.com/repos/" + Repo + "/releases/latest"))
			{
				request.SetRequestHeader("User-Agent", UserAgent);
				request.SetRequestHeader("Accept", "application/vnd.github+json");
				request.timeout = Mathf.Max(2, TimeoutSeconds);
				yield return request.SendWebRequest();

				if (request.result != UnityWebRequest.Result.Success)
				{
					Fail(request.error);
					yield break;
				}

				var release = ReleaseInfo.FromJson(request.downloadHandler.text);
				if (release == null || release.draft || release.prerelease)
				{
					Latest = null;
					Set(UpdateState.UpToDate);
					yield break;
				}

				Latest = release;
				if (!SemVer.IsNewer(release.tag_name, CurrentVersion)) ForgetAttempt();
				Set(SemVer.IsNewer(release.tag_name, CurrentVersion) ? UpdateState.Available : UpdateState.UpToDate);
			}
		}

		/// <summary>
		/// Moves the player to the new version. Does nothing unless an update is <see cref="Available"/>. On Windows a
		/// release that was already tried once opens its page instead of being installed again.
		/// </summary>
		public void Install()
		{
			if (State != UpdateState.Available || Latest == null) return;

			switch (Application.platform)
			{
				case RuntimePlatform.WindowsPlayer:
					var asset = Latest.FindAsset(WindowsAssetSuffix);
					if (asset == null || WasAttempted(Latest.tag_name)) OpenPage();
					else _downloadRoutine = StartCoroutine(DownloadAndRun(asset));
					break;
				case RuntimePlatform.Android:
				{
					var apk = Latest.FindAsset(AndroidAssetSuffix);
					var apkUrl = apk != null && UpdateVerifier.IsTrustedDownloadUrl(apk.browser_download_url, Repo) ? apk.browser_download_url : null;
					var url = !string.IsNullOrEmpty(StoreUrl) ? StoreUrl : apkUrl ?? Latest.html_url;
					if (!string.IsNullOrEmpty(url)) Application.OpenURL(url);
					break;
				}
				default:
					OpenPage();
					break;
			}
		}

		/// <summary>Stops a download in progress. The update stays <see cref="UpdateState.Available"/>.</summary>
		public void Cancel()
		{
			if (State != UpdateState.Downloading) return;
			_cancelled = true;
			StopDownload();
			Progress = 0f;
			Set(UpdateState.Available);
		}

		void OnDisable()
		{
			StopDownload();
			ReleaseInstaller();
		}

		void OnDestroy()
		{
			StopDownload();
			ReleaseInstaller();
		}

		void StopDownload()
		{
			if (_downloadRoutine != null)
			{
				StopCoroutine(_downloadRoutine);
				_downloadRoutine = null;
			}
			if (_download != null)
			{
				try { _download.Abort(); } catch (Exception) { }
				_download.Dispose();
				_download = null;
			}
		}

		void OpenPage()
		{
			var url = !string.IsNullOrEmpty(StoreUrl) ? StoreUrl : Latest?.html_url;
			if (!string.IsNullOrEmpty(url)) Application.OpenURL(url);
		}

		IEnumerator DownloadAndRun(ReleaseInfo.Asset asset)
		{
			_cancelled = false;
			var fileName = UpdateVerifier.SafeFileName(asset.name, WindowsAssetSuffix);
			if (fileName == null || !UpdateVerifier.IsTrustedDownloadUrl(asset.browser_download_url, Repo))
			{
				FailAndOpenPage("The installer does not come from this game's GitHub releases.");
				yield break;
			}

			string folder;
			string path;
			try
			{
				// A folder of our own under the player's data, not the shared temp folder.
				folder = Path.Combine(Application.persistentDataPath, "Updates");
				Directory.CreateDirectory(folder);
				path = Path.Combine(folder, fileName);
				if (File.Exists(path)) File.Delete(path);
			}
			catch (Exception exception)
			{
				FailAndOpenPage(exception.Message);
				yield break;
			}

			Progress = 0f;
			Set(UpdateState.Downloading);

			_download = UnityWebRequest.Get(asset.browser_download_url);
			_download.downloadHandler = new DownloadHandlerFile(path) { removeFileOnAbort = true };
			_download.SetRequestHeader("User-Agent", UserAgent);
			var operation = _download.SendWebRequest();
			var lastBytes = 0UL;
			var lastProgressAt = Time.unscaledTime;
			while (!operation.isDone)
			{
				if (_download.downloadedBytes != lastBytes)
				{
					lastBytes = _download.downloadedBytes;
					lastProgressAt = Time.unscaledTime;
				}
				else if (Time.unscaledTime - lastProgressAt > Mathf.Max(5, StallSeconds))
				{
					StopDownload();
					Fail("The download stalled.");
					yield break;
				}

				Progress = _download.downloadProgress;
				Changed?.Invoke();
				yield return null;
			}

			var failed = _download.result != UnityWebRequest.Result.Success;
			var error = _download.error;
			_download.Dispose();
			_download = null;
			_downloadRoutine = null;
			if (_cancelled) yield break;
			if (failed)
			{
				Fail(error);
				yield break;
			}

			// Keep the file open for reading (no writers allowed) from the check until the installer starts.
			string problem;
			try
			{
				_verifiedInstaller = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
				problem = UpdateVerifier.CheckContent(_verifiedInstaller, asset.size, asset.digest)
					?? UpdateVerifier.CheckSignature(path, RequiredPublisher);
			}
			catch (Exception exception)
			{
				problem = exception.Message;
			}

			if (problem != null)
			{
				ReleaseInstaller();
				TryDelete(path);
				// The same release would fail the same way: do not download it again on every start.
				RememberAttempt(Latest.tag_name);
				FailAndOpenPage(problem);
				yield break;
			}

			Progress = 1f;
			Set(UpdateState.Installing);
			if (Application.isEditor)
			{
				Debug.Log("[Update] Downloaded and verified " + path + " (not run in the editor).");
				ReleaseInstaller();
				yield break;
			}

			RememberAttempt(Latest.tag_name);
			try
			{
				// The Inno Setup installer replaces the game in place and starts it again when it is done.
				Process.Start(new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /CLOSEAPPLICATIONS") { UseShellExecute = true });
			}
			catch (Exception exception)
			{
				// Some scripting backends cannot start processes: the player installs from the release page instead.
				ReleaseInstaller();
				FailAndOpenPage(exception.Message);
				yield break;
			}

			yield return new WaitForSecondsRealtime(0.5f);
			Application.Quit();
		}

		void ReleaseInstaller()
		{
			if (_verifiedInstaller == null) return;
			_verifiedInstaller.Dispose();
			_verifiedInstaller = null;
		}

		static void TryDelete(string path)
		{
			try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
		}

		static bool WasAttempted(string tag) => !string.IsNullOrEmpty(tag) && PlayerPrefs.GetString(AttemptedKey, "") == tag;

		static void RememberAttempt(string tag)
		{
			PlayerPrefs.SetString(AttemptedKey, tag ?? "");
			PlayerPrefs.Save();
		}

		static void ForgetAttempt()
		{
			if (!PlayerPrefs.HasKey(AttemptedKey)) return;
			PlayerPrefs.DeleteKey(AttemptedKey);
			PlayerPrefs.Save();
		}

		void FailAndOpenPage(string message)
		{
			Debug.LogWarning("[Update] " + message);
			OpenPage();
			Fail(message);
		}

		void Fail(string message)
		{
			Error = message ?? "";
			Set(UpdateState.Failed);
		}

		void Set(UpdateState state)
		{
			State = state;
			Changed?.Invoke();
		}
	}
}
