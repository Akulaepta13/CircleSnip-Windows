"""CPU point prompts. Run from out/ with the pinned model files in models4/."""
import os
import sys
import time
from pathlib import Path

import numpy as np
import onnxruntime as rt
import psutil
from PIL import Image

def ms():
    return time.perf_counter() * 1000

def memory():
    return psutil.Process().memory_info().private // 1048576

def session(name):
    opts = rt.SessionOptions()
    opts.intra_op_num_threads = 4
    opts.add_session_config_entry("session.intra_op.allow_spinning", "0")
    return rt.InferenceSession("models4/" + name + ".onnx", opts, providers=["CPUExecutionProvider"])

def overlap(mask, x, y, w, h):
    ys = np.flatnonzero(mask.any(axis=1))
    xs = np.flatnonzero(mask.any(axis=0))
    if not len(xs):
        return 0.
    l, t, r, b = int(xs[0]), int(ys[0]), int(xs[-1])+1, int(ys[-1])+1
    common = max(0, min(r,x+w/2)-max(l,x-w/2))*max(0,min(b,y+h/2)-max(t,y-h/2))
    return common / ((r-l)*(b-t) + w*h - common)

model = sys.argv[1]
mobile = model == "mobile"
fixtures = [
    ("Wallpaper/ThemeB/img27.jpg", 1440, [(244,310,155,94),(318,244,84,62),(664,173,99,69),
                                         (995,670,86,137),(1170,532,177,462)]),
    ("Screen/img102.jpg", 1260, [(630,392,74,74)])
]
start = ms()
encoder = session("mobile_sam_image_encoder" if mobile else "efficientsam_ti_encoder")
decoder = session("sam_mask_decoder_multi" if mobile else "efficientsam_ti_decoder")
print(f"init,{model},{start:.3f},{ms()-start:.2f},{memory()}", flush=True)
for trial in range(1 if '--short' in sys.argv else 2):
    for file, width, points in fixtures:
        image = Image.open(Path(os.environ['WINDIR']) / "Web" / file).convert("RGB")
        height = round(image.height * width / image.width)
        image = image.resize((width,height))
        for x, y, w, h in points:
            start = ms()
            if mobile:
                nh = round(height * 1024 / width)
                pixels = np.asarray(image.resize((1024, nh), Image.Resampling.BILINEAR),np.float32)
                args = dict(point_coords=np.array([[[x*1024/width, y*nh/height],[0,0]]],np.float32),
                            point_labels=np.array([[1,-1]],np.float32), mask_input=np.zeros((1,1,256,256),np.float32),
                            has_mask_input=np.zeros(1,np.float32), orig_im_size=np.array([height,width],np.float32))
            else:
                pixels = np.ascontiguousarray(np.asarray(image,np.float32).transpose(2,0,1)[None])/255
                args = dict(batched_point_coords=np.array([[[[x,y]]]],np.float32),
                            batched_point_labels=np.ones((1,1,1),np.float32),orig_im_size=np.array([height,width],np.int64))
            args["image_embeddings"] = encoder.run(None,{encoder.get_inputs()[0].name:pixels})[0]
            encoded = ms()
            masks, scores, _ = decoder.run(None,args)
            decoded = ms()
            masks = masks.reshape(-1,height,width)
            # SAM's first mask is reserved for a single prediction, the next three are alternatives.
            offset = 1 if mobile and len(masks)==4 else 0
            best = offset + np.argmax(scores.ravel()[offset:])
            iou = overlap(masks[best]>0,x,y,w,h)
            print(f"click,{model},{start:.3f},{trial},{x},{encoded-start:.2f},{decoded-encoded:.2f},{ms()-start:.2f},{iou:.3f},{memory()}",flush=True)
