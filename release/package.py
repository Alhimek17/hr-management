"""Build the portable .NET and Angular package from source."""
import os
from pathlib import Path
import shutil
import subprocess
import sys

root=Path(__file__).resolve().parents[1]
os.chdir(root)
target=root/'publish'
if target.is_symlink() or (target.exists() and any(target.iterdir())):
    raise SystemExit('Move the existing publish folder before building a new release.')
if '--skip-build' not in sys.argv:
    npm='npm.cmd' if os.name=='nt' else 'npm'
    subprocess.run([npm,'ci','--prefix','frontend'],check=True)
    subprocess.run([npm,'run','build','--prefix','frontend'],check=True)
subprocess.run(['dotnet','publish','backend/HrApp.Api/HrApp.Api.csproj','-c','Release','-p:UseAppHost=false','-o',str(target)],check=True)
shutil.copytree('frontend/dist/hr-app/browser',target/'wwwroot',dirs_exist_ok=True)
for path in ('release/demo.py','release/DEMO.md'):
    shutil.copy2(path,target)
if '--verify' in sys.argv:
    subprocess.run([sys.executable,str(target/'demo.py'),'--verify'],check=True)
