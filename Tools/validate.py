"""Image comparisons for the Windows verification player. Run from the project root."""
from pathlib import Path
import numpy as np,csv
from PIL import Image
root=Path('Build/Windows/Measurements')
assert (root/'complete.txt').read_text().startswith('Errors=0 ')
rows=list(csv.DictReader((root/'frames.csv').open()))
assert len(rows)==36
assert all(int(float(r['N_brush_gpu']))==240 and float(r['p95_brush_ms'])<16.667 for r in rows if r['path']!='Source')
with (root/'comparison.csv').open('w',newline='') as out:
    table=csv.writer(out)
    table.writerow(['scene','variant','avg_abs_channel_8bit','max_abs_channel_8bit','percent_pixels_changed'])
    for scene in ['Pyramid','StillLife','Primitives','Intersection']:
        def image(tag):
            return np.asarray(Image.open(root/(scene+'-'+tag+'.png')),dtype='i2')
        opt=image('Optimized')
        assert opt.std()>12
        for name in ['NoBins','PixelSampling','NoEarlyOut','Motion','Unguided','OddNoBins']:
            dif=np.abs(image(name)-(image('OddOptimized') if name=='OddNoBins' else opt))
            peak=dif.max()
            row=[scene,name,round(dif.mean(),6),peak,round(100*(dif.max(axis=2)>0).mean(),4)]
            print(*row);table.writerow(row)
            if name in ['NoBins','OddNoBins','Motion']:assert peak==0
            if name=='Unguided':assert dif.mean()>.1
            if name=='PixelSampling':assert dif.mean()<.1
        assert np.abs(opt-image('InMotion')).mean()>1
print('Validation OK')
