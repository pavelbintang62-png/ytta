#!/bin/sh
# Butuh mono (mcs). Jalanin di folder ini.
mcs -target:winexe -out:MirrorHP.exe -resource:desk.apk,desk.apk \
  -r:System.Windows.Forms,System.Drawing,System.Web.Extensions,System.IO.Compression,System.IO.Compression.FileSystem MirrorHP.cs
