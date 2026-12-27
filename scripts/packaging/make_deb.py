#!/usr/bin/env python3
"""
Simple, pure-Python Debian package (.deb) builder.
Requires zero external tools (no dpkg-deb or ar needed).
"""
import os
import sys
import io
import time
import tarfile
import argparse

def create_ar_header(filename: str, size: int, mode: int = 0o100644, mtime: int = 0) -> bytes:
    """Format a BSD/GNU standard 60-byte ar file entry header."""
    # File name (16 bytes, ASCII, right padded with spaces, trailing slash for GNU ar)
    name_field = f"{filename}/".ljust(16)
    # Modification timestamp (12 bytes)
    mtime_field = str(mtime).ljust(12)
    # Owner ID (6 bytes)
    owner_field = "0".ljust(6)
    # Group ID (6 bytes)
    group_field = "0".ljust(6)
    # File mode (8 bytes octal)
    mode_field = oct(mode).ljust(8)
    # File size (10 bytes)
    size_field = str(size).ljust(10)
    # Magic end of header (2 bytes)
    magic = b"`\n"
    
    header = (name_field + mtime_field + owner_field + group_field + mode_field + size_field).encode('ascii')
    header += magic
    assert len(header) == 60, f"Header size is {len(header)}, must be 60"
    return header

def tar_directory(src_dir: str, prefix: str = ".") -> bytes:
    """Create a gzipped tar archive of a directory tree."""
    out = io.BytesIO()
    with tarfile.open(fileobj=out, mode="w:gz") as tar:
        for root, dirs, files in os.walk(src_dir):
            dirs.sort()
            files.sort()
            rel_root = os.path.relpath(root, src_dir)
            target_dir = os.path.normpath(os.path.join(prefix, rel_root))
            
            if rel_root != ".":
                ti = tarfile.TarInfo(target_dir)
                ti.type = tarfile.DIRTYPE
                ti.mode = 0o755
                ti.mtime = int(time.time())
                ti.uname = "root"
                ti.gname = "root"
                tar.addfile(ti)
                
            for f in files:
                full_path = os.path.join(root, f)
                target_file = os.path.normpath(os.path.join(target_dir, f))
                
                # Check for symlink
                if os.path.islink(full_path):
                    ti = tarfile.TarInfo(target_file)
                    ti.type = tarfile.SYMTYPE
                    ti.linkname = os.readlink(full_path)
                    ti.mtime = int(time.time())
                    ti.uname = "root"
                    ti.gname = "root"
                    tar.addfile(ti)
                else:
                    is_exec = os.access(full_path, os.X_OK)
                    mode = 0o755 if is_exec else 0o644
                    with open(full_path, "rb") as fp:
                        data = fp.read()
                    ti = tarfile.TarInfo(target_file)
                    ti.size = len(data)
                    ti.mode = mode
                    ti.mtime = int(time.time())
                    ti.uname = "root"
                    ti.gname = "root"
                    tar.addfile(ti, io.BytesIO(data))
    return out.getvalue()

def build_deb(control_dir: str, data_dir: str, output_deb_path: str):
    """Build .deb file from control_dir and data_dir."""
    print(f"[*] Building Debian package -> {output_deb_path}")
    debian_binary = b"2.0\n"
    control_tar = tar_directory(control_dir, prefix=".")
    data_tar = tar_directory(data_dir, prefix=".")
    
    with open(output_deb_path, "wb") as deb:
        # Global ar magic header: "!<arch>\n" (8 bytes)
        deb.write(b"!<arch>\n")
        
        # 1. debian-binary
        deb.write(create_ar_header("debian-binary", len(debian_binary)))
        deb.write(debian_binary)
        if len(debian_binary) % 2 != 0:
            deb.write(b"\n")
            
        # 2. control.tar.gz
        deb.write(create_ar_header("control.tar.gz", len(control_tar)))
        deb.write(control_tar)
        if len(control_tar) % 2 != 0:
            deb.write(b"\n")
            
        # 3. data.tar.gz
        deb.write(create_ar_header("data.tar.gz", len(data_tar)))
        deb.write(data_tar)
        if len(data_tar) % 2 != 0:
            deb.write(b"\n")
            
    print(f"[+] Package created successfully ({os.path.getsize(output_deb_path)} bytes)")

def main():
    parser = argparse.ArgumentParser(description="Build Debian package without dpkg-deb")
    parser.add_argument("--control-dir", required=True, help="Directory containing control file, postinst, etc.")
    parser.add_argument("--data-dir", required=True, help="Directory structure of files to install (e.g. opt/..., usr/...)")
    parser.add_argument("--output", required=True, help="Output .deb path")
    args = parser.parse_args()
    
    build_deb(args.control_dir, args.data_dir, args.output)

if __name__ == "__main__":
    main()
