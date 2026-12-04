import subprocess
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).with_name("prepare-dev-dashboards.sh")


class PrepareDevDashboardsTests(unittest.TestCase):
    def seed_dashboards(self, root):
        files = {
            "dev/bench/cli/index.html": "CLI benchmarks",
            "dev/bench/ps/index.html": "PowerShell benchmarks",
            "dev/bench/startup-cli/index.html": "CLI startup",
            "dev/bench/startup-ps/index.html": "PowerShell startup",
            "dev/bench/cli/data.js": "benchmark data",
            "dev/bench/traces/latest.json": "trace data",
            "dev/test-coverage/index.html": "coverage",
            "dev/test-coverage/data.js": "coverage data",
            "dev/test-coverage/extension-test-coverage.json": "coverage evidence",
        }
        for name, content in files.items():
            path = root / "gh-pages-data" / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content)
        return files

    def run_prepare(self, root):
        return subprocess.run(
            ["bash", str(SCRIPT)], cwd=root, capture_output=True, text=True
        )

    def test_preserves_dashboard_urls_and_data_without_wiki(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            files = self.seed_dashboards(root)
            (root / "gh-pages-data" / "index.html").write_text("old wiki")

            result = self.run_prepare(root)

            self.assertEqual(result.returncode, 0, result.stderr)
            published = root / "pages"
            for name, content in files.items():
                self.assertEqual((published / name).read_text(), content)
            self.assertTrue((published / ".nojekyll").is_file())
            self.assertFalse((published / "index.html").exists())
            self.assertFalse((root / "wiki").exists())

    def test_rejects_incomplete_dashboard_site_before_staging(self):
        for missing in (
            "dev/bench/cli/index.html",
            "dev/test-coverage/index.html",
        ):
            with self.subTest(missing=missing):
                with tempfile.TemporaryDirectory() as directory:
                    root = Path(directory)
                    self.seed_dashboards(root)
                    (root / "gh-pages-data" / missing).unlink()

                    result = self.run_prepare(root)

                    self.assertNotEqual(result.returncode, 0)
                    self.assertIn(f"Missing dashboard: {missing}", result.stderr)
                    self.assertFalse((root / "pages").exists())


if __name__ == "__main__":
    unittest.main()
