"""
GPU Utility Module for CUDA Detection and Device Management
"""
import os
import threading
import torch
import logging

logger = logging.getLogger(__name__)

# Global lock to serialize GPU inference across camera threads and prevent VRAM workspace spikes
GPU_INFERENCE_LOCK = threading.RLock()

# Global singleton registry of loaded YOLO models so 20 cameras share 1 copy in VRAM
_SHARED_MODELS = {}
_SHARED_MODELS_LOCK = threading.Lock()

class GPUManager:
    """Manages GPU/CUDA device selection and availability"""
    
    _instance = None
    _device = None
    _cuda_available = None
    
    def __new__(cls):
        if cls._instance is None:
            cls._instance = super(GPUManager, cls).__new__(cls)
            cls._instance._initialize()
        return cls._instance
    
    def _initialize(self):
        """Initialize GPU detection"""
        self._cuda_available = torch.cuda.is_available()
        
        if self._cuda_available:
            self._device = torch.device('cuda')
            gpu_name = torch.cuda.get_device_name(0)
            gpu_memory = torch.cuda.get_device_properties(0).total_memory / (1024**3)  # Convert to GB
            logger.info("=" * 60)
            logger.info("CUDA GPU DETECTED AND ENABLED")
            logger.info("=" * 60)
            logger.info(f"GPU Device: {gpu_name}")
            logger.info(f"GPU Memory: {gpu_memory:.2f} GB")
            logger.info(f"CUDA Version: {torch.version.cuda}")
            logger.info(f"PyTorch Version: {torch.__version__}")
            logger.info("All models will run on GPU for maximum performance")
            logger.info("=" * 60)
        else:
            self._device = torch.device('cpu')
            logger.warning("=" * 60)
            logger.warning("CUDA NOT AVAILABLE - RUNNING ON CPU")
            logger.warning("=" * 60)
            logger.warning("GPU acceleration is not available on this system")
            logger.warning("Models will run on CPU (slower performance)")
            logger.warning("To enable GPU:")
            logger.warning("1. Install NVIDIA GPU drivers")
            logger.warning("2. Install CUDA toolkit")
            logger.warning("3. Install PyTorch with CUDA support:")
            logger.warning("   pip install torch torchvision --index-url https://download.pytorch.org/whl/cu118")
            logger.warning("=" * 60)
    
    @property
    def device(self):
        """Get the current device (cuda or cpu)"""
        return self._device
    
    @property
    def is_cuda_available(self):
        """Check if CUDA is available"""
        return self._cuda_available
    
    def get_device_name(self):
        """Get the device name"""
        if self._cuda_available:
            return f"CUDA GPU: {torch.cuda.get_device_name(0)}"
        return "CPU"
    
    def get_memory_info(self):
        """Get GPU memory information"""
        if not self._cuda_available:
            return None
        
        allocated = torch.cuda.memory_allocated(0) / (1024**3)  # GB
        reserved = torch.cuda.memory_reserved(0) / (1024**3)  # GB
        total = torch.cuda.get_device_properties(0).total_memory / (1024**3)  # GB
        
        return {
            'allocated': allocated,
            'reserved': reserved,
            'total': total,
            'free': total - allocated
        }
    
    def log_memory_usage(self):
        """Log current GPU memory usage"""
        if not self._cuda_available:
            return
        
        mem_info = self.get_memory_info()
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
    Get the appropriate device (CUDA GPU or CPU)
    
    Returns:
        torch.device: The device to use for model inference
    """
    gpu_manager = GPUManager()
    return gpu_manager.device


def is_cuda_available():
    """
    Check if CUDA is available
    
    Returns:
        bool: True if CUDA is available, False otherwise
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
    Optimize a YOLO model for GPU inference
    
    Args:
        model: YOLO model instance
        
    Returns:
        model: Optimized model
    """
    gpu_manager = GPUManager()
    
    if gpu_manager.is_cuda_available:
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
        
        # Enable CUDA optimizations (keep cudnn.benchmark=False to avoid multi-GB workspace bloat across 20 streams)
        torch.backends.cudnn.benchmark = False
        torch.backends.cudnn.enabled = True
        
        logger.info("CUDA optimizations enabled (cudnn.enabled=True, memory-safe mode)")
    
    return model


def get_shared_yolo_model(model_path: str):
    """
    Loads a YOLO model once into GPU VRAM and returns the shared singleton instance
    across all camera threads to prevent VRAM overflow into CPU RAM.
    """
    if not model_path:
        return None
    norm_key = os.path.normcase(os.path.abspath(str(model_path)))
    with _SHARED_MODELS_LOCK:
        if norm_key in _SHARED_MODELS:
            logger.info(f"Reusing shared GPU model from pool: {os.path.basename(model_path)}")
            return _SHARED_MODELS[norm_key]

        from ultralytics import YOLO
        logger.info(f"Loading shared YOLO model into GPU pool from {model_path}")
        model = YOLO(model_path)
        model = optimize_model_for_gpu(model)
        _SHARED_MODELS[norm_key] = model
        return model
