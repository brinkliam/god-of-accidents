"""Stand-in for the brotli module: fontTools only needs decompress(), and Node has that built in."""
import subprocess
MODE_FONT = 2
class error(Exception): pass
def decompress(data):
    r = subprocess.run(['node', '-e', "const z=require('zlib');const c=[];process.stdin.on('data',d=>c.push(d)).on('end',()=>process.stdout.write(z.brotliDecompressSync(Buffer.concat(c))))"], input=bytes(data), capture_output=True)
    if r.returncode: raise error(r.stderr.decode())
    return r.stdout
def compress(data, mode=2, quality=11): raise error('not needed')
