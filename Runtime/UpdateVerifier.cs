using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ITKamianets.Engine.Update
{
	/// <summary>
	/// Checks a downloaded installer before it is run: where it came from, its file name, its size, its SHA-256 digest
	/// and, when a publisher is required, its Authenticode signature. Everything here is pure and testable outside Play mode.
	/// </summary>
	public static class UpdateVerifier
	{
		/// <summary>
		/// True when <paramref name="url"/> is an https download of a release asset of <paramref name="repo"/> on github.com,
		/// for example <c>https://github.com/Owner/Game/releases/download/v1.2.0/Game-Setup.exe</c>.
		/// </summary>
		public static bool IsTrustedDownloadUrl(string url, string repo)
		{
			if (string.IsNullOrEmpty(url) || !IsRepoName(repo)) return false;
			if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
			if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort) return false;
			if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
			if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
			var prefix = "/" + repo + "/releases/download/";
			return uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& uri.AbsolutePath.Length > prefix.Length
				&& uri.AbsolutePath.IndexOf("/../", StringComparison.Ordinal) < 0;
		}

		/// <summary>True for <c>owner/name</c> with the characters GitHub allows.</summary>
		public static bool IsRepoName(string repo)
		{
			if (string.IsNullOrEmpty(repo)) return false;
			var parts = repo.Split('/');
			if (parts.Length != 2) return false;
			foreach (var part in parts)
			{
				if (part.Length == 0 || part == "." || part == "..") return false;
				foreach (var c in part)
					if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')) return false;
			}
			return true;
		}

		/// <summary>
		/// The asset name reduced to a plain file name that ends with <paramref name="suffix"/>, or null when nothing
		/// safe is left. Folders, drive letters and characters Windows does not allow are dropped.
		/// </summary>
		public static string SafeFileName(string assetName, string suffix)
		{
			if (string.IsNullOrWhiteSpace(assetName)) return null;
			var name = assetName.Replace('\\', '/');
			var slash = name.LastIndexOf('/');
			if (slash >= 0) name = name.Substring(slash + 1);
			name = name.Trim();
			if (name.Length == 0 || name == "." || name == "..") return null;
			foreach (var c in Path.GetInvalidFileNameChars())
				if (name.IndexOf(c) >= 0) return null;
			if (name.IndexOf(':') >= 0) return null;
			if (!string.IsNullOrEmpty(suffix) && !name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return null;
			return name;
		}

		/// <summary>The lowercase hex SHA-256 from a GitHub asset <c>digest</c> such as <c>sha256:ab12…</c>, or null.</summary>
		public static string ParseSha256(string digest)
		{
			if (string.IsNullOrWhiteSpace(digest)) return null;
			var text = digest.Trim();
			const string prefix = "sha256:";
			if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
			var hex = text.Substring(prefix.Length).ToLowerInvariant();
			if (hex.Length != 64) return null;
			foreach (var c in hex)
				if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
			return hex;
		}

		/// <summary>Lowercase hex SHA-256 of the stream from its current position to the end.</summary>
		public static string Sha256Hex(Stream stream)
		{
			using (var sha = SHA256.Create())
			{
				var hash = sha.ComputeHash(stream);
				var chars = new char[hash.Length * 2];
				const string digits = "0123456789abcdef";
				for (var i = 0; i < hash.Length; i++)
				{
					chars[i * 2] = digits[hash[i] >> 4];
					chars[i * 2 + 1] = digits[hash[i] & 15];
				}
				return new string(chars);
			}
		}

		/// <summary>
		/// Compares the open file with the size and digest GitHub reported. Returns null when it matches, otherwise the reason.
		/// The stream is read from the start and left open.
		/// </summary>
		public static string CheckContent(Stream file, long expectedSize, string digest)
		{
			if (file == null) return "The download is missing.";
			if (expectedSize <= 0) return "The release does not report the installer size.";
			if (file.Length != expectedSize) return "The installer size does not match the release.";
			var expected = ParseSha256(digest);
			if (expected == null) return "The release does not report a SHA-256 digest for the installer.";
			file.Position = 0;
			var actual = Sha256Hex(file);
			file.Position = 0;
			return actual == expected ? null : "The installer digest does not match the release.";
		}

		/// <summary>
		/// Checks the Authenticode signature of <paramref name="path"/> and that the signer's subject contains
		/// <paramref name="publisher"/>. Returns null when it is valid, otherwise the reason. Windows only; elsewhere it fails.
		/// </summary>
		public static string CheckSignature(string path, string publisher)
		{
			if (string.IsNullOrWhiteSpace(publisher)) return null;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
			try
			{
				var trust = WinTrust.Verify(path);
				if (trust != 0) return "The installer signature is not valid (0x" + trust.ToString("X8") + ").";
				var certificate = X509Certificate.CreateFromSignedFile(path);
				var subject = certificate?.Subject ?? "";
				return subject.IndexOf(publisher, StringComparison.OrdinalIgnoreCase) >= 0
					? null
					: "The installer is signed by someone else.";
			}
			catch (Exception exception)
			{
				return "The installer signature could not be checked: " + exception.Message;
			}
#else
			return "Signature checks are only available on Windows.";
#endif
		}

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
		static class WinTrust
		{
			static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

			[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
			struct FileInfo
			{
				public uint cbStruct;
				[MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
				public IntPtr hFile;
				public IntPtr pgKnownSubject;
			}

			[StructLayout(LayoutKind.Sequential)]
			struct Data
			{
				public uint cbStruct;
				public IntPtr pPolicyCallbackData;
				public IntPtr pSIPClientData;
				public uint dwUIChoice;
				public uint fdwRevocationChecks;
				public uint dwUnionChoice;
				public IntPtr pFile;
				public uint dwStateAction;
				public IntPtr hWVTStateData;
				public IntPtr pwszURLReference;
				public uint dwProvFlags;
				public uint dwUIContext;
				public IntPtr pSignatureSettings;
			}

			[DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
			static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref Data data);

			public static int Verify(string path)
			{
				var file = new FileInfo { cbStruct = (uint)Marshal.SizeOf(typeof(FileInfo)), pcwszFilePath = path };
				var filePointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
				try
				{
					Marshal.StructureToPtr(file, filePointer, false);
					var data = new Data
					{
						cbStruct = (uint)Marshal.SizeOf(typeof(Data)),
						dwUIChoice = 2, // WTD_UI_NONE
						fdwRevocationChecks = 0, // WTD_REVOKE_NONE
						dwUnionChoice = 1, // WTD_CHOICE_FILE
						pFile = filePointer,
						dwStateAction = 0, // WTD_STATEACTION_IGNORE
						dwProvFlags = 0x00000010, // WTD_SAFER_FLAG
					};
					var action = GenericVerifyV2;
					return WinVerifyTrust(IntPtr.Zero, ref action, ref data);
				}
				finally
				{
					Marshal.DestroyStructure(filePointer, typeof(FileInfo));
					Marshal.FreeHGlobal(filePointer);
				}
			}
		}
#endif
	}
}
