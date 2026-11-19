"""Setuptools configuration and Windows-UTF8-safe editable install hook."""

from pathlib import Path
import sys
from setuptools import setup
from setuptools.command.develop import develop as _develop


class UnicodeSafeDevelop(_develop):
    """Ensures editable .pth works even when repo path contains non-ANSI characters (e.g., Arabic)."""

    def run(self):
        super().run()
        site_packages = Path(sys.prefix) / "Lib" / "site-packages"
        if not site_packages.exists():
            # POSIX fallback
            site_packages = Path(self.install_dir)
        pth_file = site_packages / "zu_auditintel.pth"
        # Pure ASCII statement executed by site.addpackage() using dynamic sitedir
        pth_file.write_text(
            "import pathlib, sys; _p = str(pathlib.Path(sitedir).resolve().parents[2]); _p not in sys.path and sys.path.insert(0, _p)\n",
            encoding="ascii",
        )


setup(cmdclass={"develop": UnicodeSafeDevelop})
