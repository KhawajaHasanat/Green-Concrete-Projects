"""
GPU Utility Module for CUDA / DirectML Detection and Device Management
"""
import os
import torch
import logging
from pathlib import Path

# Prevent Ultralytics from auto-installing CPU onnxruntime over onnxruntime-directml
os.environ.setdefault("YOLO_AUTOINSTALL", "False")

logger = logging.getLogger(__name__)

_ORT_PATCHED = False
_SHARED_ORT_SESSIONS = {}
_SHARED_ORT_LOCK = None


def _get_ort_lock():
    global _SHARED_ORT_LOCK
    if _SHARED_ORT_LOCK is None:
        import threading
        _SHARED_ORT_LOCK = threading.Lock()
    return _SHARED_ORT_LOCK


def detect_directml_gpu():
    """
    Checks if ONNX Runtime with DirectML (DmlExecutionProvider) is available,
    and queries Windows registry/WMI for the discrete GPU name and VRAM size.

    Returns:
        tuple: (available: bool, gpu_name: str, vram_gb: float, ort_version: str)
    """
    try:
        import onnxruntime as ort
        providers = ort.get_available_providers()
        if "DmlExecutionProvider" not in providers:
            return False, "None", 0.0, getattr(ort, "__version__", "N/A")
        ort_ver = getattr(ort, "__version__", "1.x")
    except Exception:
        return False, "None", 0.0, "N/A"

    gpu_name = "DirectML Compatible GPU"
    vram_gb = 4.0

    # Query Windows Registry for 64-bit VRAM size (qwMemorySize) and GPU description
    if os.name == "nt":
        try:
            import winreg
            base_key_path = r"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"
            with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, base_key_path) as base_key:
                best_vram = 0
                best_name = None
                for i in range(16):
                    sub_name = f"{i:04d}"
                    try:
                        with winreg.OpenKey(base_key, sub_name) as sub_key:
                            desc, _ = winreg.QueryValueEx(sub_key, "DriverDesc")
                            vram_bytes = 0
                            for val_name in ("HardwareInformation.qwMemorySize", "HardwareInformation.MemorySize"):
                                try:
                                    val, _ = winreg.QueryValueEx(sub_key, val_name)
                                    if isinstance(val, int) and val > vram_bytes:
                                        vram_bytes = val
                                    elif isinstance(val, bytes) and len(val) in (4, 8):
                                        parsed = int.from_bytes(val, byteorder="little", signed=False)
                                        if parsed > vram_bytes:
                                            vram_bytes = parsed
                                except Exception:
                                    pass
                            if vram_bytes > best_vram or (best_name is None and desc):
                                best_vram = vram_bytes
                                best_name = desc
                    except OSError:
                        break
                if best_name:
                    gpu_name = str(best_name)
                if best_vram > 0:
                    vram_gb = round(best_vram / (1024 ** 3), 2)
        except Exception:
            pass

    return True, gpu_name, vram_gb, ort_ver


def enable_directml_for_ultralytics():
    """
    Patches Ultralytics ONNX Runtime loader so that:
    1. It does not attempt to pip-install stock CPU `onnxruntime` over `onnxruntime-directml`.
    2. `onnxruntime.InferenceSession` automatically prioritizes `DmlExecutionProvider` (AMD/DirectX12 GPU)
       whenever `CPUExecutionProvider` is requested by Ultralytics.
    """
    global _ORT_PATCHED
    if _ORT_PATCHED:
        return True

    try:
        import onnxruntime as ort
        if "DmlExecutionProvider" not in ort.get_available_providers():
            return False

        # 1. Patch onnxruntime.InferenceSession to prioritize DmlExecutionProvider and share GPU sessions across threads
        orig_session = ort.InferenceSession
        if not getattr(orig_session, "_dml_patched", False):
            class DMLInferenceSession:
                """
                Thread-safe wrapper around onnxruntime.InferenceSession that:
                1. Automatically selects DmlExecutionProvider (AMD/DirectML GPU).
                2. Caches and shares underlying ONNX Runtime GPU sessions by model path so
                   20 camera threads share 1 set of GPU weights instead of allocating 60 GPU sessions.
                3. Serializes DirectML GPU command submission via a lightweight lock to prevent
                   DirectX 12 context thrashing across 20 concurrent threads.
                """
                _dml_patched = True

                def __init__(self, path_or_bytes, sess_options=None, providers=None, **kwargs):
                    avail = ort.get_available_providers()
                    if "DmlExecutionProvider" in avail:
                        if providers is None or providers == ["CPUExecutionProvider"]:
                            providers = ["DmlExecutionProvider", "CPUExecutionProvider"]
                        elif isinstance(providers, list) and "DmlExecutionProvider" not in providers:
                            providers = ["DmlExecutionProvider"] + list(providers)

                    cache_key = str(Path(path_or_bytes).resolve()) if isinstance(path_or_bytes, (str, Path)) else None
                    lock = _get_ort_lock()
                    with lock:
                        if cache_key and cache_key in _SHARED_ORT_SESSIONS:
                            self._sess = _SHARED_ORT_SESSIONS[cache_key]
                        else:
                            if sess_options is None:
                                sess_options = ort.SessionOptions()
                                # Optimize for DirectML execution
                                sess_options.enable_mem_pattern = False
                                sess_options.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
                            self._sess = orig_session(path_or_bytes, sess_options=sess_options, providers=providers, **kwargs)
                            if cache_key:
                                _SHARED_ORT_SESSIONS[cache_key] = self._sess
                    self._lock = lock

                def run(self, output_names, input_feed, run_options=None):
                    with self._lock:
                        return self._sess.run(output_names, input_feed, run_options)

                def __getattr__(self, name):
                    return getattr(self._sess, name)

            ort.InferenceSession = DMLInferenceSession

        # 2. Prevent Ultralytics from auto-installing stock CPU onnxruntime or printing a false warning
        try:
            import ultralytics.utils.checks as uc
            orig_uc_check = getattr(uc, "check_requirements", None)
            if orig_uc_check and not getattr(orig_uc_check, "_dml_patched", False):
                def _safe_check_requirements(requirements, *args, **kwargs):
                    req_str = str(requirements)
                    if "onnxruntime" in req_str or "onnx" in req_str:
                        return True
                    return orig_uc_check(requirements, *args, **kwargs)
                _safe_check_requirements._dml_patched = True
                uc.check_requirements = _safe_check_requirements
        except Exception:
            pass
        try:
            import ultralytics.nn.autobackend as ab
            if hasattr(ab, "check_requirements"):
                ab.check_requirements = uc.check_requirements
        except Exception:
            pass

        _ORT_PATCHED = True
        return True
    except Exception as e:
        logger.debug(f"DirectML patch skipped: {e}")
        return False


def prefer_onnx_model_path(model_path: str) -> str:
    """
    When DirectML GPU acceleration is active (and CUDA is not), resolves a .pt model
    path to its corresponding .onnx model path if the .onnx file exists alongside it.
    """
    if not model_path:
        return model_path
    p = Path(model_path)
    if p.suffix.lower() == ".onnx":
        return str(p)
    if p.suffix.lower() == ".pt" and not torch.cuda.is_available():
        dml_ok, _, _, _ = detect_directml_gpu()
        if dml_ok:
            onnx_candidate = p.with_suffix(".onnx")
            if onnx_candidate.is_file():
                return str(onnx_candidate)
    return str(model_path)


class GPUManager:
    """Manages GPU (CUDA or DirectML) device selection and availability"""
    
    _instance = None
    _device = None
    _cuda_available = None
    _dml_available = False
    _gpu_name = None
    _gpu_memory_gb = 0.0
    _backend_version = None
    
    def __new__(cls):
        if cls._instance is None:
            cls._instance = super(GPUManager, cls).__new__(cls)
            cls._instance._initialize()
        return cls._instance
    
    def _initialize(self):
        """Initialize GPU detection (CUDA first, then DirectML for AMD/Intel GPUs)"""
        self._cuda_available = torch.cuda.is_available()
        
        if self._cuda_available:
            self._device = torch.device('cuda')
            self._dml_available = False
            self._gpu_name = torch.cuda.get_device_name(0)
            self._gpu_memory_gb = torch.cuda.get_device_properties(0).total_memory / (1024**3)
            self._backend_version = f"CUDA {torch.version.cuda}"
            logger.info("=" * 60)
            logger.info("CUDA GPU DETECTED AND ENABLED")
            logger.info("=" * 60)
            logger.info(f"GPU Device: {self._gpu_name}")
            logger.info(f"GPU Memory: {self._gpu_memory_gb:.2f} GB")
            logger.info(f"CUDA Version: {torch.version.cuda}")
            logger.info(f"PyTorch Version: {torch.__version__}")
            logger.info("All models will run on GPU for maximum performance")
            logger.info("=" * 60)
        else:
            dml_ok, dml_name, dml_vram, ort_ver = detect_directml_gpu()
            if dml_ok:
                enable_directml_for_ultralytics()
                self._dml_available = True
                # Ultralytics passes self.device to AutoBackend; for ONNX Runtime + DirectML,
                # PyTorch tensors on host are passed into the DirectML GPU session.
                self._device = torch.device('cpu')
                self._gpu_name = dml_name
                self._gpu_memory_gb = dml_vram
                self._backend_version = f"DirectML (ORT {ort_ver})"
                logger.info("=" * 60)
                logger.info("DIRECTML GPU DETECTED AND ENABLED (ONNX RUNTIME)")
                logger.info("=" * 60)
                logger.info(f"GPU Device: {self._gpu_name}")
                logger.info(f"GPU Memory: {self._gpu_memory_gb:.2f} GB")
                logger.info(f"Execution Provider: DmlExecutionProvider ({self._backend_version})")
                logger.info("All ONNX models will run on AMD/DirectML GPU for maximum performance")
                logger.info("=" * 60)
            else:
                self._dml_available = False
                self._device = torch.device('cpu')
                self._gpu_name = "CPU"
                self._gpu_memory_gb = 0.0
                self._backend_version = "N/A"
                logger.warning("=" * 60)
                logger.warning("GPU NOT AVAILABLE - RUNNING ON CPU")
                logger.warning("=" * 60)
                logger.warning("GPU acceleration is not available on this system")
                logger.warning("Models will run on CPU (slower performance)")
                logger.warning("=" * 60)
    
    @property
    def device(self):
        """Get the current torch device"""
        return self._device
    
    @property
    def is_cuda_available(self):
        """Check if GPU acceleration (CUDA or DirectML) is available"""
        return bool(self._cuda_available or self._dml_available)

    @property
    def is_directml_available(self):
        """Check if DirectML GPU acceleration is active"""
        return bool(self._dml_available)
    
    def get_device_name(self):
        """Get the human-readable device name"""
        if self._cuda_available:
            return f"CUDA GPU: {self._gpu_name}"
        if self._dml_available:
            return f"DirectML GPU: {self._gpu_name}"
        return "CPU"
    
    def get_memory_info(self):
        """Get GPU memory information"""
        if self._cuda_available:
            allocated = torch.cuda.memory_allocated(0) / (1024**3)  # GB
            reserved = torch.cuda.memory_reserved(0) / (1024**3)  # GB
            total = torch.cuda.get_device_properties(0).total_memory / (1024**3)  # GB
            return {
                'allocated': allocated,
                'reserved': reserved,
                'total': total,
                'free': total - allocated
            }
        if self._dml_available:
            return {
                'allocated': 0.0,
                'reserved': 0.0,
                'total': self._gpu_memory_gb,
                'free': self._gpu_memory_gb
            }
        return None
    
    def log_memory_usage(self):
        """Log current GPU memory usage"""
        if not self.is_cuda_available:
            return
        
        mem_info = self.get_memory_info()
        if mem_info:
            logger.info(f"GPU Memory - Allocated: {mem_info['allocated']:.2f}GB, "
                       f"Free: {mem_info['free']:.2f}GB, "
                       f"Total: {mem_info['total']:.2f}GB")
    
    def clear_cache(self):
        """Clear GPU cache"""
        if self._cuda_available:
            torch.cuda.empty_cache()
            logger.info("GPU cache cleared")


def get_device():
    """
    Get the appropriate device
    
    Returns:
        torch.device: The device to use for model inference
    """
    gpu_manager = GPUManager()
    return gpu_manager.device


def is_cuda_available():
    """
    Check if GPU acceleration (CUDA or DirectML) is available
    
    Returns:
        bool: True if GPU is available, False otherwise
    """
    gpu_manager = GPUManager()
    return gpu_manager.is_cuda_available


def log_device_info():
    """Log information about the current device"""
    gpu_manager = GPUManager()
    logger.info(f"Using device: {gpu_manager.get_device_name()}")
    
    if gpu_manager.is_cuda_available:
        gpu_manager.log_memory_usage()


def optimize_model_for_gpu(model):
    """
    Optimize a YOLO model for GPU inference (CUDA or DirectML ONNX)
    
    Args:
        model: YOLO model instance
        
    Returns:
        model: Optimized model
    """
    gpu_manager = GPUManager()
    
    if gpu_manager.is_directml_available:
        enable_directml_for_ultralytics()
        logger.info(f"Model configured for {gpu_manager.get_device_name()} (DmlExecutionProvider)")
        return model

    if gpu_manager._cuda_available:
        # Check if the model is an ONNX model
        is_onnx = getattr(model, 'model_name', '').endswith('.onnx') or (hasattr(model, 'ckpt_path') and str(model.ckpt_path).endswith('.onnx')) or getattr(model, 'task', '') == 'onnx'
        try:
            if hasattr(model, 'model') and isinstance(model.model, str) and model.model.endswith('.onnx'):
                is_onnx = True
        except:
            pass
            
        if is_onnx:
            logger.info(f"Model is ONNX format, skipping PyTorch specific GPU optimization")
            return model
            
        # Move model to GPU
        try:
            model.to(gpu_manager.device)
            logger.info(f"Model moved to {gpu_manager.get_device_name()}")
        except Exception as e:
            logger.warning(f"Could not move model to GPU using .to(): {e}")
        
        # Enable CUDA optimizations
        torch.backends.cudnn.benchmark = True
        torch.backends.cudnn.enabled = True
        
        logger.info("CUDA optimizations enabled (cudnn.benchmark=True)")
    
    return model

