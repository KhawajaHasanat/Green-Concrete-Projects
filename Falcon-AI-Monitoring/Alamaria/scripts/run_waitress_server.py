import os
import sys
import logging
from waitress import serve
from falcon_service import app

# Configure logging for waitress
logging.basicConfig(
    level=logging.INFO,
    format='%(asctime)s - %(name)s - %(levelname)s - %(message)s'
)
logger = logging.getLogger('waitress')

if __name__ == '__main__':
    port = 5000
    print(f"Starting Waitress server on port {port}...")
    logger.info(f"Serving Falcon Detection API on http://0.0.0.0:{port}")
    serve(app, host='0.0.0.0', port=port, threads=8)
