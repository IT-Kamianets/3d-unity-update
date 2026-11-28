using System.IO;
using System.Text;
using NUnit.Framework;

namespace ITKamianets.Engine.Update.Tests
{
	public class UpdateTests
	{
		[TestCase("v0.3.1", "0.3.0", true)]
		[TestCase("0.3.0", "0.3.0", false)]
		[TestCase("v0.2.9", "0.3.0", false)]
		[TestCase("v1.0.0", "0.9.9", true)]
		[TestCase("v0.10.0", "0.9.0", true)]
		[TestCase("v1.0.0-beta", "0.9.9", true)]
		[TestCase("v1.0.0", "1.0.0-beta", true)]
		[TestCase("v1.0.0-beta", "1.0.0", false)]
		[TestCase("v1.0.0-rc", "1.0.0-beta", true)]
		[TestCase("v1.0.0-beta", "1.0.0-beta", false)]
		[TestCase("not a version", "0.3.0", false)]
		[TestCase("v0.1.0", "", true)]
		public void Newer_versions_are_found(string latest, string current, bool expected)
		{
			Assert.AreEqual(expected, SemVer.IsNewer(latest, current));
		}

		const string Json = "{\"tag_name\":\"v0.4.0\",\"name\":\"Hippodrome 0.4.0\",\"body\":\"Notes\",\"html_url\":\"https://github.com/x/y/releases/tag/v0.4.0\",\"draft\":false,\"prerelease\":false,"
			+ "\"assets\":[{\"name\":\"Temnorid-Hippodrome-Setup.exe\",\"browser_download_url\":\"https://example.com/setup.exe\",\"size\":123},{\"name\":\"game.zip\",\"browser_download_url\":\"https://example.com/game.zip\",\"size\":9}]}";

		[Test]
		public void A_github_release_is_read_and_its_installer_found()
		{
			var release = ReleaseInfo.FromJson(Json);
			Assert.IsNotNull(release);
			Assert.AreEqual("0.4.0", release.Version);
			var installer = release.FindAsset("-Setup.exe");
			Assert.IsNotNull(installer);
			Assert.AreEqual("https://example.com/setup.exe", installer.browser_download_url);
			Assert.IsNull(release.FindAsset(".apk"));
		}

		[Test]
		public void Something_that_is_not_a_release_is_ignored()
		{
			Assert.IsNull(ReleaseInfo.FromJson(""));
			Assert.IsNull(ReleaseInfo.FromJson("{\"message\":\"Not Found\"}"));
			Assert.IsNull(ReleaseInfo.FromJson("<html>"));
		}
	
		const string Repo = "WebArtWork/hippodrome.temnorid.com";

		[TestCase("https://github.com/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", true)]
		[TestCase("https://GitHub.com/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", true)]
		[TestCase("http://github.com/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", false)]
		[TestCase("https://example.com/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", false)]
		[TestCase("https://github.com.evil.com/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", false)]
		[TestCase("https://github.com/Someone/else/releases/download/v0.4.0/Game-Setup.exe", false)]
		[TestCase("https://user@github.com/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", false)]
		[TestCase("https://github.com:8443/WebArtWork/hippodrome.temnorid.com/releases/download/v0.4.0/Game-Setup.exe", false)]
		[TestCase("https://github.com/WebArtWork/hippodrome.temnorid.com/releases/download/", false)]
		[TestCase("", false)]
		public void Only_this_games_github_release_downloads_are_trusted(string url, bool expected)
		{
			Assert.AreEqual(expected, UpdateVerifier.IsTrustedDownloadUrl(url, Repo));
		}

		[TestCase("Game-Setup.exe", "Game-Setup.exe")]
		[TestCase("../../Startup/Game-Setup.exe", "Game-Setup.exe")]
		[TestCase(@"..\..\Game-Setup.exe", "Game-Setup.exe")]
		[TestCase("C:Game-Setup.exe", null)]
		[TestCase("Game-Setup.exe.txt", null)]
		[TestCase("..", null)]
		[TestCase("", null)]
		public void Asset_names_become_plain_file_names(string name, string expected)
		{
			Assert.AreEqual(expected, UpdateVerifier.SafeFileName(name, "-Setup.exe"));
		}

		[Test]
		public void The_installer_must_match_the_release_size_and_digest()
		{
			var bytes = Encoding.UTF8.GetBytes("installer");
			string hex;
			using (var stream = new MemoryStream(bytes)) hex = UpdateVerifier.Sha256Hex(stream);

			using (var file = new MemoryStream(bytes))
			{
				Assert.IsNull(UpdateVerifier.CheckContent(file, bytes.Length, "sha256:" + hex));
				Assert.IsNull(UpdateVerifier.CheckContent(file, bytes.Length, "SHA256:" + hex.ToUpperInvariant()));
				Assert.IsNotNull(UpdateVerifier.CheckContent(file, bytes.Length + 1, "sha256:" + hex));
				Assert.IsNotNull(UpdateVerifier.CheckContent(file, bytes.Length, "sha256:" + new string('0', 64)));
				Assert.IsNotNull(UpdateVerifier.CheckContent(file, bytes.Length, ""), "a release without a digest is not trusted");
				Assert.IsNotNull(UpdateVerifier.CheckContent(file, 0, "sha256:" + hex), "a release without a size is not trusted");
			}
		}

		[Test]
		public void The_release_digest_is_read()
		{
			var json = "{\"tag_name\":\"v1.0.0\",\"assets\":[{\"name\":\"A-Setup.exe\",\"browser_download_url\":\"https://github.com/a/b/releases/download/v1.0.0/A-Setup.exe\",\"size\":5,\"digest\":\"sha256:abc\"}]}";
			Assert.AreEqual("sha256:abc", ReleaseInfo.FromJson(json).FindAsset("-Setup.exe").digest);
			Assert.IsNull(UpdateVerifier.ParseSha256("sha256:abc"));
			Assert.IsNull(UpdateVerifier.ParseSha256("md5:" + new string('a', 64)));
		}

		[Test]
		public void No_publisher_means_no_signature_check()
		{
			Assert.IsNull(UpdateVerifier.CheckSignature("missing.exe", ""));
			Assert.IsNotNull(UpdateVerifier.CheckSignature("missing.exe", "CN=IT Kamianets"));
		}
	}
}
