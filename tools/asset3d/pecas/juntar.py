import sys
from PIL import Image
out=sys.argv[1]; ims=[Image.open(p) for p in sys.argv[2:]]
f=Image.new("RGB",(sum(i.size[0] for i in ims),max(i.size[1] for i in ims))); x=0
for i in ims: f.paste(i,(x,0)); x+=i.size[0]
f.save(out)
